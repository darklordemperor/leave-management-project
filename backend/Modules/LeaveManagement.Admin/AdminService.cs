using System.Globalization;
using System.Text;
using LeaveManagement.Admin.Contracts;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Admin;

internal sealed class AdminService(IUserDirectory users, IStaffDirectory staff, IDepartmentDirectory departments)
{
    public async Task<Page<AdminUserResponse>> ListUsersAsync(
        PageRequest page,
        string? search,
        string? role,
        CancellationToken cancellationToken)
    {
        var parsedRole = Enum.TryParse<UserRole>(role, ignoreCase: true, out var r) ? r : (UserRole?)null;
        var userPage = await users.ListUsersPageAsync(page, search, parsedRole, cancellationToken);
        var userIds = userPage.Items.Select(user => user.Id).ToArray();
        var profiles = await staff.GetStaffByUserIdsAsync(userIds, cancellationToken);
        var managerIds = profiles.Values
            .Where(profile => profile.ManagerId.HasValue)
            .Select(profile => profile.ManagerId!.Value)
            .Distinct()
            .ToArray();
        var managerUsernames = await users.GetUsernamesAsync(managerIds, cancellationToken);

        return new Page<AdminUserResponse>(
            [
                .. userPage.Items.Select(user =>
                {
                    var profile = profiles.GetValueOrDefault(user.Id);
                    return new AdminUserResponse(
                        user.Id,
                        user.Username,
                        user.Role.ToString(),
                        profile?.FirstName,
                        profile?.LastName,
                        profile?.Department,
                        profile?.ManagerId is { } managerId ? managerUsernames.GetValueOrDefault(managerId) : null,
                        user.CreatedAt,
                        profile?.AnnualLeaveBalance,
                        profile?.SickLeaveBalance,
                        user.IsActive,
                        user.IsLockedOut,
                        user.HasTwoFactor,
                        profile?.OtherLeaveBalances,
                        profile?.WorkingDays,
                        profile?.LastWorkingDay,
                        profile?.AnnualDaysTooMany ?? 0,
                        profile?.EmployedSince);
                })
            ],
            userPage.NextCursor);
    }

    public async Task<(bool Found, string? Error)> UpdateEmployeeManagerAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        string? managerUsername,
        CancellationToken cancellationToken)
    {
        var employee = await users.FindUserAsync(employeeUserId, cancellationToken);
        if (employee is null)
        {
            return (false, null);
        }

        if (employee.Role != UserRole.Employee)
        {
            return (true, "Only employees can be assigned a manager.");
        }

        Guid? managerId = null;
        string? resolvedManagerUsername = null;
        if (!string.IsNullOrWhiteSpace(managerUsername))
        {
            var manager = await users.FindManagerByUsernameAsync(managerUsername.Trim(), cancellationToken);
            if (manager is null)
            {
                return (true, "Manager username was not found.");
            }

            managerId = manager.Id;
            resolvedManagerUsername = manager.Username;
        }

        var updated = await staff.UpdateEmployeeManagerAsync(
            hrAdminUserId, employeeUserId, managerId, resolvedManagerUsername, cancellationToken);
        return (updated, null);
    }

    public async Task<(bool Found, string? Error)> UpdateEmployeeBalanceAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        UpdateEmployeeBalanceRequest request,
        CancellationToken cancellationToken)
    {
        var others = request.OtherLeaveBalances ?? new Dictionary<string, decimal>();
        decimal[] balances = [request.AnnualLeaveBalance, request.SickLeaveBalance, .. others.Values];
        if (balances.Any(days => days is < 0 or > 365))
        {
            return (true, "Leave balances must be between 0 and 365.");
        }

        if (balances.Any(days => days * 2m % 1m != 0m))
        {
            return (true, "Leave balances must be in 0.5-day increments.");
        }

        if (others.Count > 0 && others.Keys.Except(await staff.ListOtherBalanceTypesAsync(cancellationToken)).Any())
        {
            return (true, "There is no such leave type with a balance.");
        }

        var employee = await users.FindUserAsync(employeeUserId, cancellationToken);
        if (employee is null)
        {
            return (false, null);
        }

        if (employee.Role == UserRole.HRAdmin)
        {
            return (true, "HR admins have no leave balances.");
        }

        var updated = await staff.UpdateEmployeeBalanceAsync(
            hrAdminUserId, employeeUserId, request.AnnualLeaveBalance, request.SickLeaveBalance, others, cancellationToken);
        return (updated, null);
    }

    public async Task<(bool Found, string? Error)> UpdateProfileAsync(
        Guid hrAdminUserId,
        Guid userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken)
    {
        string?[] values = [request.FirstName?.Trim(), request.LastName?.Trim(), request.Department?.Trim()];
        if (values.Any(value => value is not { Length: > 0 and <= 100 }))
        {
            return (true, "First name, last name, and department need 1 to 100 characters.");
        }

        if (await departments.ResolveAsync(values[2], cancellationToken) is not { } department)
        {
            return (true, "There is no such department.");
        }

        if (request.EmployedSince is { } since && (since.Year < 1950 || since > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)))
        {
            return (true, "The first day of work cannot be in the future.");
        }

        return (
            await staff.UpdateProfileAsync(
                hrAdminUserId, userId, values[0]!, values[1]!, department, request.EmployedSince, cancellationToken),
            null);
    }

    public Task<(bool Found, string? Error)> UpdateWorkingDaysAsync(
        Guid hrAdminUserId,
        Guid userId,
        UpdateWorkingDaysRequest request,
        CancellationToken cancellationToken)
    {
        return staff.UpdateWorkingDaysAsync(hrAdminUserId, userId, request.WorkingDays, cancellationToken);
    }

    public Task<RolloverPreviewResponse> PreviewYearlyRolloverAsync(
        RunRolloverRequest request,
        CancellationToken cancellationToken)
    {
        return staff.PreviewYearlyRolloverAsync(request, cancellationToken);
    }

    public Task<(YearlyRolloverResponse? Result, string? Error)> RunYearlyRolloverAsync(
        Guid hrAdminUserId,
        RunRolloverRequest request,
        CancellationToken cancellationToken)
    {
        return staff.RunYearlyRolloverAsync(hrAdminUserId, request, cancellationToken);
    }

    public Task<IReadOnlyList<YearlyRolloverResponse>> ListRolloversAsync(CancellationToken cancellationToken)
    {
        return staff.ListRolloversAsync(cancellationToken);
    }

    public async Task WriteLeaveRequestsCsvAsync(
        Stream output,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        string? status,
        string? department,
        string? lang,
        CancellationToken cancellationToken)
    {
        var batches = staff.ReadLeaveRequestsForReportAsync(dateFrom, dateTo, status, department, cancellationToken);
        await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        var isThai = string.Equals(lang?.Trim(), "th", StringComparison.OrdinalIgnoreCase);
        await writer.WriteLineAsync(isThai
            ? "รหัส,ชื่อพนักงาน,แผนก,ประเภทการลา,วันที่เริ่ม,วันที่สิ้นสุด,จำนวนวัน,ช่วงเวลา,สถานะ,เหตุผล,เหตุผลที่ปฏิเสธ,วันที่สร้าง (UTC)"
            : "Id,EmployeeName,Department,LeaveType,StartDate,EndDate,Days,HalfDay,Status,Reason,RejectionReason,CreatedAtUtc");

        await foreach (var rows in batches)
        {
            foreach (var row in rows)
            {
                await writer.WriteLineAsync(string.Join(",",
                    Csv(row.Id.ToString()),
                    Csv(row.EmployeeName),
                    Csv(row.Department),
                    Csv(row.LeaveType),
                    Csv(row.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    Csv(row.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    Csv(row.Days.ToString(CultureInfo.InvariantCulture)),
                    Csv(row.HalfDay),
                    Csv(row.Status),
                    Csv(row.Reason),
                    Csv(row.RejectionReason ?? string.Empty),
                    Csv(row.CreatedAt.ToString("O", CultureInfo.InvariantCulture))));
            }

            await writer.FlushAsync(cancellationToken);
        }
    }

    public async Task WriteActivityLogsCsvAsync(
        Stream output,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        string? lang,
        CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        var isThai = string.Equals(lang?.Trim(), "th", StringComparison.OrdinalIgnoreCase);
        await writer.WriteLineAsync(isThai
            ? "รหัส,เวลาที่เกิดเหตุการณ์ (UTC),ผู้ดำเนินการ,การกระทำ,รายละเอียด,รหัสคำขอลา"
            : "Id,CreatedAtUtc,ActorUsername,Action,Message,LeaveRequestId");

        await foreach (var logs in staff.ReadActivityForReportAsync(dateFrom, dateTo, cancellationToken))
        {
            var usernames = await users.GetUsernamesAsync(
                [.. logs.Select(l => l.ActorUserId).Distinct()], cancellationToken);
            foreach (var log in logs)
            {
                await writer.WriteLineAsync(string.Join(",",
                    Csv(log.Id.ToString()),
                    Csv(log.CreatedAt.ToString("O", CultureInfo.InvariantCulture)),
                    Csv(usernames.GetValueOrDefault(log.ActorUserId, "unknown")),
                    Csv(log.Action),
                    Csv(log.Message),
                    Csv(log.LeaveRequestId?.ToString() ?? string.Empty)));
            }

            await writer.FlushAsync(cancellationToken);
        }
    }

    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        return $"\"{safe.Replace("\"", "\"\"")}\"";
    }

    public async Task<Page<ActivityLogResponse>> ListActivityLogsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var activity = await staff.ListActivityAsync(page, cancellationToken);
        var usernames = await users.GetUsernamesAsync(
            [.. activity.Items.Select(entry => entry.ActorUserId).Distinct()], cancellationToken);

        return new Page<ActivityLogResponse>(
            [
                .. activity.Items.Select(entry => new ActivityLogResponse(
                    entry.Id,
                    entry.Action,
                    entry.ActorUserId,
                    usernames.GetValueOrDefault(entry.ActorUserId, "unknown"),
                    entry.Message,
                    entry.CreatedAt,
                    entry.LeaveRequestId))
            ],
            activity.NextCursor);
    }
}
