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
                var policy = await policies.GetAsync(cancellationToken);
                dbContext.EmployeeProfiles.Add(new EmployeeProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Department = user.Department,
                    ManagerId = user.ManagerId,
                    AnnualLeaveBalance = policy.DefaultAnnualDays,
                    SickLeaveBalance = policy.DefaultSickDays,
                    OtherLeaveBalances = (await ListOtherBalancesAsync(cancellationToken))
                        .ToDictionary(type => type.Name, type => type.DefaultDays!.Value),
                    JoinedAt = user.RegisteredAt
                });
                break;
        }
    }

    public async Task<IReadOnlyList<StaffMember>> ListStaffAsync(CancellationToken cancellationToken)
    {
        var employees = await dbContext.EmployeeProfiles
            .AsNoTracking()
            .Select(p => new StaffMember(
                p.UserId, p.FirstName, p.LastName, p.Department, p.ManagerId, p.AnnualLeaveBalance, p.SickLeaveBalance,
                p.OtherLeaveBalances))
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .AsNoTracking()
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, null, null, null, null))
            .ToListAsync(cancellationToken);
        return [.. employees, .. managers];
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
                p.OtherLeaveBalances))
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, null, null, null, null))
            .ToListAsync(cancellationToken);

        return employees.Concat(managers).ToDictionary(member => member.UserId);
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

            profile.AnnualLeaveBalance = annualLeaveBalance;
            profile.SickLeaveBalance = sickLeaveBalance;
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

                profile.OtherLeaveBalances[type.Name] = days;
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

    public Task<YearlyRolloverResponse?> RunYearlyRolloverAsync(
        Guid hrAdminUserId,
        RunRolloverRequest request,
        CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            if (await dbContext.YearlyRollovers.AnyAsync(r => r.Year == request.Year, token))
            {
                return (YearlyRolloverResponse?)null;
            }

            var profiles = await types.LockAllProfilesAsync(token);
            var others = await ListOtherBalancesAsync(token);

            foreach (var profile in profiles)
            {
                foreach (var type in others)
                {
                    profile.OtherLeaveBalances[type.Name] = type.DefaultDays!.Value;
                }

                var carryOver = Math.Min(profile.AnnualLeaveBalance, request.MaxCarryOverDays);
                profile.AnnualLeaveBalance = carryOver + request.AnnualEntitlement;
                profile.SickLeaveBalance = request.SickEntitlement;
            }

            var now = DateTime.UtcNow;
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
            return new YearlyRolloverResponse(
                rollover.Id,
                rollover.Year,
                rollover.AnnualEntitlement,
                rollover.SickEntitlement,
                rollover.MaxCarryOverDays,
                rollover.EmployeesUpdated,
                rollover.ExecutedAt);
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
