using System.Runtime.CompilerServices;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class StaffRepository(
    AppDbContext dbContext,
    ITransactionRunner transactions,
    ILeavePolicyRepository policies,
    ILeaveTypeRepository types) : IStaffDirectory, INewUserHandler
{
    private const int ReportBatchSize = 1000;
    private const string TooMuchBooked = "These people already booked more leave in that year than they would get: ";

    public async Task HandleAsync(NewUser user, CancellationToken cancellationToken)
    {
        switch (user.Role)
        {
            case UserRole.Manager:
                dbContext.ManagerProfiles.Add(new ManagerProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Department = user.Department
                });
                break;
            case UserRole.Employee:
                break;
            default:
                return;
        }

        // Managers take leave too
        var policy = await policies.GetAsync(cancellationToken);
        var others = (await ListOtherBalancesAsync(cancellationToken))
            .ToDictionary(type => type.Name, type => type.DefaultDays!.Value);
        var source = new BalanceChangeSource(user.Id, user.RegisteredAt);
        var profile = new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Department = user.Department,
            ManagerId = user.Role == UserRole.Employee ? user.ManagerId : null,
            BalanceYear = user.RegisteredAt.Year,
            JoinedAt = user.RegisteredAt
        };
        profile.Start(policy.AnnualDaysFrom(user.RegisteredAt), policy.DefaultSickDays, others, source);

        // HR may have started the next year already, in December
        var started = await dbContext.YearlyRollovers.AsNoTracking()
            .Where(rollover => rollover.Year > user.RegisteredAt.Year)
            .OrderBy(rollover => rollover.Year)
            .ToListAsync(cancellationToken);
        foreach (var rollover in started)
        {
            profile.TryStartYear(
                rollover.Year,
                policy.DayRules.Annual(profile, rollover.Year, rollover.AnnualEntitlement),
                policy.DayRules.Sick(profile, rollover.SickEntitlement),
                others,
                rollover.MaxCarryOverDays,
                source);
        }

        dbContext.EmployeeProfiles.Add(profile);
    }

    public async Task<IReadOnlyList<StaffMember>> ListStaffAsync(CancellationToken cancellationToken)
    {
        var employees = await dbContext.EmployeeProfiles
            .AsNoTracking()
            .Select(p => new StaffMember(
                p.UserId, p.FirstName, p.LastName, p.Department, p.ManagerId, p.AnnualLeaveBalance, p.SickLeaveBalance,
                p.OtherLeaveBalances, WorkWeek.ToNames(p.WorkingDays), p.LastWorkingDay, p.LeavingDaysTooMany, p.EmployedSince))
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .AsNoTracking()
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, null, null, null, null, null, null, 0))
            .ToListAsync(cancellationToken);
        return [.. employees.Concat(managers).DistinctBy(member => member.UserId)];
    }

    public async Task<IReadOnlyCollection<string>> ListOtherBalanceTypesAsync(CancellationToken cancellationToken)
    {
        return [.. (await ListOtherBalancesAsync(cancellationToken)).Select(type => type.Name)];
    }

    /// <summary>The types that HR added and that have a balance.</summary>
    private async Task<IReadOnlyList<LeaveTypeDefinition>> ListOtherBalancesAsync(CancellationToken cancellationToken)
    {
        return [.. (await types.ListAsync(cancellationToken)).Where(type => type is { IsBuiltIn: false, DefaultDays: not null })];
    }

    public async Task<IReadOnlyDictionary<Guid, StaffMember>> GetStaffByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, StaffMember>();
        }

        var employees = await dbContext.EmployeeProfiles
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => new StaffMember(
                p.UserId, p.FirstName, p.LastName, p.Department, p.ManagerId, p.AnnualLeaveBalance, p.SickLeaveBalance,
                p.OtherLeaveBalances, WorkWeek.ToNames(p.WorkingDays), p.LastWorkingDay, p.LeavingDaysTooMany, p.EmployedSince))
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, null, null, null, null, null, null, 0))
            .ToListAsync(cancellationToken);

        // A manager has both, and the first one knows the balances
        return employees.Concat(managers).DistinctBy(member => member.UserId).ToDictionary(member => member.UserId);
    }

    public Task<bool> UpdateEmployeeManagerAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        Guid? managerUserId,
        string? managerUsername,
        CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            var profiles = await dbContext.EmployeeProfiles
                .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = {employeeUserId} FOR UPDATE""")
                .ToListAsync(token);
            var profile = profiles.SingleOrDefault();
            if (profile is null)
            {
                return false;
            }

            profile.ManagerId = managerUserId;
            dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = hrAdminUserId,
                Action = ActivityAction.EmployeeManagerChanged,
                Message = managerUsername is null
                    ? $"HR admin unassigned manager for {profile.FullName}."
                    : $"HR admin assigned {profile.FullName} to manager {managerUsername}.",
                CreatedAt = DateTime.UtcNow
            });

            await dbContext.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    public async Task<bool> UpdateEmployeeBalanceAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        decimal annualLeaveBalance,
        decimal sickLeaveBalance,
        IReadOnlyDictionary<string, decimal> otherLeaveBalances,
        CancellationToken cancellationToken)
    {
        var others = await ListOtherBalancesAsync(cancellationToken);
        return await transactions.RunAsync(async token =>
        {
            var profiles = await dbContext.EmployeeProfiles
                .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = {employeeUserId} FOR UPDATE""")
                .ToListAsync(token);
            var profile = profiles.SingleOrDefault();
            if (profile is null)
            {
                return false;
            }

            var source = new BalanceChangeSource(hrAdminUserId, DateTime.UtcNow);
            profile.SetBalance(LeaveType.Annual, annualLeaveBalance, BalanceChangeReason.AdjustedByHr, source);
            profile.SetBalance(LeaveType.Sick, sickLeaveBalance, BalanceChangeReason.AdjustedByHr, source);
            dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = hrAdminUserId,
                Action = ActivityAction.EmployeeBalanceAdjusted,
                Message = $"HR admin updated {profile.FullName} balances to {annualLeaveBalance} annual and {sickLeaveBalance} sick days.",
                CreatedAt = DateTime.UtcNow
            });
            foreach (var type in others)
            {
                if (!otherLeaveBalances.TryGetValue(type.Name, out var days)
                    || days == profile.OtherLeaveBalances.GetValueOrDefault(type.Name, type.DefaultDays!.Value))
                {
                    continue;
                }

                profile.OtherLeaveBalances.TryAdd(type.Name, type.DefaultDays!.Value);
                profile.SetBalance(type.Name, days, BalanceChangeReason.AdjustedByHr, source);
                dbContext.ActivityLogs.Add(new ActivityLog
                {
                    Id = Guid.NewGuid(),
                    ActorUserId = hrAdminUserId,
                    Action = ActivityAction.EmployeeBalanceAdjusted,
                    Message = $"HR admin set the {type.Name} leave balance of {profile.FullName} to {days} days.",
                    CreatedAt = DateTime.UtcNow
                });
            }

            await dbContext.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    public Task<bool> UpdateProfileAsync(
        Guid hrAdminUserId,
        Guid userId,
        string firstName,
        string lastName,
        string department,
        DateOnly? employedSince,
        CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            var employee = (await dbContext.EmployeeProfiles
                .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
                .ToListAsync(token)).SingleOrDefault();
            var manager = (await dbContext.ManagerProfiles
                .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
                .ToListAsync(token)).SingleOrDefault();
            if (employee is null && manager is null)
            {
                return false;
            }

            var before = employee is not null
                ? Describe(employee.FullName, employee.Department, employee.EmployedSince)
                : Describe($"{manager!.FirstName} {manager.LastName}", manager.Department, null);
            var after = Describe($"{firstName} {lastName}", department, employee is null ? null : employedSince);
            if (before == after)
            {
                return true;
            }

            if (employee is not null)
            {
                (employee.FirstName, employee.LastName, employee.Department) = (firstName, lastName, department);
                employee.EmployedSince = employedSince;
            }

            if (manager is not null)
            {
                (manager.FirstName, manager.LastName, manager.Department) = (firstName, lastName, department);
            }

            dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = hrAdminUserId,
                Action = ActivityAction.ProfileChanged,
                Message = $"HR admin changed the profile of {before} to {after}.",
                CreatedAt = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        static string Describe(string name, string department, DateOnly? since) =>
            since is { } day ? $"{name} ({department}, since {day:yyyy-MM-dd})" : $"{name} ({department})";
    }

    public async Task<(bool Found, string? Error)> UpdateWorkingDaysAsync(
        Guid hrAdminUserId,
        Guid userId,
        IReadOnlyCollection<string>? workingDays,
        CancellationToken cancellationToken)
    {
        if (WorkWeek.Parse(workingDays) is not { } workWeek)
        {
            return (true, "Choose at least one day of the week, such as Monday.");
        }

        return await transactions.RunAsync<(bool, string?)>(async token =>
        {
            var profile = (await dbContext.EmployeeProfiles
                .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
                .ToListAsync(token)).SingleOrDefault();
            if (profile is null)
            {
                return (false, null);
            }

            if (profile.WorkingDays != workWeek)
            {
                dbContext.ActivityLogs.Add(new ActivityLog
                {
                    Id = Guid.NewGuid(),
                    ActorUserId = hrAdminUserId,
                    Action = ActivityAction.ProfileChanged,
                    Message = $"HR admin changed the working days of {profile.FullName} from {Describe(profile.WorkingDays)} to {Describe(workWeek)}.",
                    CreatedAt = DateTime.UtcNow
                });
                profile.WorkingDays = workWeek;
                await dbContext.SaveChangesAsync(token);
            }

            return (true, null);
        }, cancellationToken);

        static string Describe(int workWeek) => string.Join(", ", WorkWeek.ToNames(workWeek));
    }

    public async Task<RolloverPreviewResponse> PreviewYearlyRolloverAsync(
        RunRolloverRequest request,
        CancellationToken cancellationToken)
    {
        var rules = (await policies.GetAsync(cancellationToken)).DayRules;
        var completed = await dbContext.YearlyRollovers.AnyAsync(r => r.Year == request.Year, cancellationToken);
        var newDays = (await ListOtherBalancesAsync(cancellationToken))
            .ToDictionary(type => type.Name, type => type.DefaultDays!.Value);
        var others = newDays.ToDictionary();
        var profiles = await dbContext.EmployeeProfiles
            .AsNoTracking()
            .Where(profile => profile.BalanceYear < request.Year)
            .ToListAsync(cancellationToken);

        return new RolloverPreviewResponse(
            request.Year,
            completed,
            [
                .. profiles.Select(ToRow)
                    .OrderByDescending(row => row.Conflicts.Count > 0)
                    .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            ]);

        RolloverPreviewRow ToRow(EmployeeProfile profile)
        {
            var annual = rules.Annual(profile, request.Year, request.AnnualEntitlement);
            var sick = rules.Sick(profile, request.SickEntitlement);
            newDays[LeaveType.Annual] = annual;
            newDays[LeaveType.Sick] = sick;
            var before = profile.AnnualLeaveBalance;
            var carriedOver = Math.Min(before, request.MaxCarryOverDays);
            var booked = profile.TakenIn(request.Year, LeaveType.Annual);
            var left = profile.DaysLeftAfterStart(request.Year, newDays, request.MaxCarryOverDays);
            // The same calculation as the rollover. Nobody saves the profile
            var fits = profile.TryStartYear(
                request.Year, annual, sick, others, request.MaxCarryOverDays,
                new BalanceChangeSource(profile.UserId, DateTime.UtcNow));
            return new RolloverPreviewRow(
                profile.UserId,
                profile.FullName,
                profile.Department,
                before,
                carriedOver,
                before - carriedOver,
                booked,
                fits ? profile.AnnualLeaveBalance : left[LeaveType.Annual],
                fits ? profile.SickLeaveBalance : left[LeaveType.Sick],
                [.. left.Where(type => type.Value < 0).Select(type => type.Key).Order()],
                annual,
                sick);
        }
    }

    public Task<(YearlyRolloverResponse? Result, string? Error)> RunYearlyRolloverAsync(
        Guid hrAdminUserId,
        RunRolloverRequest request,
        CancellationToken cancellationToken)
    {
        return transactions.RunAsync<(YearlyRolloverResponse?, string?)>(async token =>
        {
            if (await dbContext.YearlyRollovers.AnyAsync(r => r.Year == request.Year, token))
            {
                return (null, null);
            }

            var now = DateTime.UtcNow;
            var source = new BalanceChangeSource(hrAdminUserId, now);
            var rules = (await policies.GetAsync(token)).DayRules;
            var others = (await ListOtherBalancesAsync(token))
                .ToDictionary(type => type.Name, type => type.DefaultDays!.Value);
            // Who joined in the new year has its days already
            var profiles = (await types.LockAllProfilesAsync(token))
                .Where(profile => profile.BalanceYear < request.Year)
                .ToList();
            var refused = profiles
                .Where(profile => !profile.TryStartYear(
                    request.Year,
                    rules.Annual(profile, request.Year, request.AnnualEntitlement),
                    rules.Sick(profile, request.SickEntitlement),
                    others,
                    request.MaxCarryOverDays,
                    source))
                .Select(profile => profile.FullName)
                .ToList();
            if (refused.Count > 0)
            {
                return (null, $"{TooMuchBooked}{string.Join(", ", refused.Take(5))}{(refused.Count > 5 ? ", ..." : "")}");
            }

            var rollover = new YearlyRollover
            {
                Id = Guid.NewGuid(),
                Year = request.Year,
                AnnualEntitlement = request.AnnualEntitlement,
                SickEntitlement = request.SickEntitlement,
                MaxCarryOverDays = request.MaxCarryOverDays,
                EmployeesUpdated = profiles.Count,
                ExecutedByUserId = hrAdminUserId,
                ExecutedAt = now
            };

            dbContext.YearlyRollovers.Add(rollover);
            dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = hrAdminUserId,
                Action = ActivityAction.YearlyRolloverCompleted,
                Message = $"HR admin completed {request.Year} yearly rollover for {profiles.Count} employees (annual +{request.AnnualEntitlement}, carry-over cap {request.MaxCarryOverDays}, sick {request.SickEntitlement}).",
                CreatedAt = now
            });

            await dbContext.SaveChangesAsync(token);
            return (new YearlyRolloverResponse(
                rollover.Id,
                rollover.Year,
                rollover.AnnualEntitlement,
                rollover.SickEntitlement,
                rollover.MaxCarryOverDays,
                rollover.EmployeesUpdated,
                rollover.ExecutedAt), null);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<YearlyRolloverResponse>> ListRolloversAsync(CancellationToken cancellationToken)
    {
        return await dbContext.YearlyRollovers
            .AsNoTracking()
            .OrderByDescending(r => r.Year)
            .Select(r => new YearlyRolloverResponse(
                r.Id, r.Year, r.AnnualEntitlement, r.SickEntitlement, r.MaxCarryOverDays, r.EmployeesUpdated, r.ExecutedAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Pages through the query instead of streaming one: with retries switched on, EF keeps the whole result of a query in
    /// memory anyway. So a row that changes meanwhile is exported as it was when its batch was read.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<LeaveReportRow>> ReadLeaveRequestsForReportAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        string? status,
        string? department,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        PageCursor? after = null;
        while (true)
        {
            var batch = await ReadLeaveRequestsAsync(dateFrom, dateTo, status, department, after, cancellationToken);
            if (batch.Count > 0)
            {
                yield return batch;
            }

            if (batch.Count < ReportBatchSize)
            {
                yield break;
            }

            after = new PageCursor(batch[^1].CreatedAt, batch[^1].Id);
        }
    }

    private async Task<IReadOnlyList<LeaveReportRow>> ReadLeaveRequestsAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        string? status,
        string? department,
        PageCursor? after,
        CancellationToken cancellationToken)
    {
        var requests = dbContext.LeaveRequests.AsNoTracking();
        if (dateFrom is { } from)
        {
            requests = requests.Where(r => r.EndDate >= from);
        }

        if (dateTo is { } to)
        {
            requests = requests.Where(r => r.StartDate <= to);
        }

        if (Enum.TryParse<LeaveRequestStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            requests = requests.Where(r => r.Status == parsedStatus);
        }

        if (after is not null)
        {
            requests = requests.Where(r => EF.Functions.LessThan(
                ValueTuple.Create(r.CreatedAt, r.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var profiles = dbContext.EmployeeProfiles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(department))
        {
            var dept = department.Trim();
            profiles = profiles.Where(p => EF.Functions.ILike(p.Department, dept));
        }

        var rows = await (
            from r in requests
            join p in profiles on r.EmployeeId equals p.UserId
            orderby r.CreatedAt descending, r.Id descending
            select new
            {
                r.Id,
                r.EmployeeId,
                p.FirstName,
                p.LastName,
                p.Department,
                r.LeaveType,
                r.StartDate,
                r.EndDate,
                r.Days,
                r.HalfDay,
                r.Status,
                r.Reason,
                r.RejectionReason,
                r.CreatedAt
            })
            .Take(ReportBatchSize)
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new LeaveReportRow(
                r.Id,
                r.EmployeeId,
                $"{r.FirstName} {r.LastName}".Trim(),
                r.Department,
                r.LeaveType,
                r.StartDate,
                r.EndDate,
                r.Days,
                r.HalfDay.ToString(),
                r.Status.ToString(),
                r.Reason,
                r.RejectionReason,
                r.CreatedAt))
        ];
    }

    public async IAsyncEnumerable<IReadOnlyList<LeaveActivity>> ReadActivityForReportAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        PageCursor? after = null;
        while (true)
        {
            var batch = await ReadActivityAsync(dateFrom, dateTo, after, cancellationToken);
            if (batch.Count > 0)
            {
                yield return batch;
            }

            if (batch.Count < ReportBatchSize)
            {
                yield break;
            }

            after = new PageCursor(batch[^1].CreatedAt, batch[^1].Id);
        }
    }

    private async Task<IReadOnlyList<LeaveActivity>> ReadActivityAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        PageCursor? after,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ActivityLogs.AsNoTracking();
        if (dateFrom is { } from)
        {
            var startUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(log => log.CreatedAt >= startUtc);
        }

        if (dateTo is { } to)
        {
            var endUtc = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(log => log.CreatedAt < endUtc);
        }

        if (after is not null)
        {
            query = query.Where(log => EF.Functions.LessThan(
                ValueTuple.Create(log.CreatedAt, log.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Take(ReportBatchSize)
            .Select(log => new LeaveActivity(
                log.Id, log.Action.ToString(), log.ActorUserId, log.Message, log.CreatedAt, log.LeaveRequestId))
            .ToListAsync(cancellationToken);
    }

    public async Task<Page<LeaveActivity>> ListActivityAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = dbContext.ActivityLogs.AsQueryable();

        if (page.After is { } after)
        {
            query = query.Where(log => EF.Functions.LessThan(
                ValueTuple.Create(log.CreatedAt, log.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var logs = await query
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Take(page.Limit + 1)
            .Select(log => new LeaveActivity(
                log.Id, log.Action.ToString(), log.ActorUserId, log.Message, log.CreatedAt, log.LeaveRequestId))
            .ToListAsync(cancellationToken);
        return Page<LeaveActivity>.From(logs, page.Limit, log => new PageCursor(log.CreatedAt, log.Id));
    }
}
