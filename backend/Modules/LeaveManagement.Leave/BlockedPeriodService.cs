using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <summary>
/// Days on which HR wants everybody at work. They stop new requests only: leave that exists stays, and HR can still enter
/// leave for somebody.
/// </summary>
internal sealed class BlockedPeriodService(IBlockedPeriodRepository repository, IDepartmentDirectory departments)
{
    private const int MaxDays = 366;
    public const string InvalidPeriod = "A period without leave needs an end on or after its start, and at most 366 days";
    public const string UnknownDepartment = "There is no such department";
    public static readonly string InvalidReason = $"The reason needs 1 to {BlockedPeriod.MaxReasonLength} characters";

    /// <summary>Employees and managers only get those that are for them.</summary>
    public async Task<IReadOnlyList<BlockedPeriodResponse>> ListAsync(
        Guid userId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var periods = await repository.ListFromAsync(DateOnly.FromDateTime(DateTime.UtcNow), cancellationToken);
        if (role != UserRole.HRAdmin)
        {
            var department = await repository.FindDepartmentOfAsync(userId, cancellationToken);
            periods = [.. periods.Where(period => period.Department is null || period.Department == department)];
        }

        return [.. periods.Select(ToResponse)];
    }

    public async Task<(BlockedPeriodResponse? Period, string? Error)> AddAsync(
        Guid hrAdminUserId,
        CreateBlockedPeriodRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate || request.EndDate.DayNumber - request.StartDate.DayNumber >= MaxDays)
        {
            return (null, InvalidPeriod);
        }

        if (request.Reason?.Trim() is not { Length: > 0 and <= BlockedPeriod.MaxReasonLength } reason)
        {
            return (null, InvalidReason);
        }

        string? department = null;
        if (!string.IsNullOrWhiteSpace(request.Department))
        {
            department = await departments.ResolveAsync(request.Department, cancellationToken);
            if (department is null)
            {
                return (null, UnknownDepartment);
            }
        }

        var period = new BlockedPeriod
        {
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Department = department,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        };
        repository.Add(period);
        repository.AddActivityLog(ActivityLog.ForSettings(hrAdminUserId, $"HR admin blocked leave {Describe(period)}."));
        await repository.SaveChangesAsync(cancellationToken);
        return (ToResponse(period), null);
    }

    public async Task<bool> DeleteAsync(Guid hrAdminUserId, Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(id, cancellationToken) is not { } period)
        {
            return false;
        }

        repository.Remove(period);
        repository.AddActivityLog(ActivityLog.ForSettings(hrAdminUserId, $"HR admin allowed leave again {Describe(period)}."));
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>The first day of work in the time between both dates on which leave is not possible.</summary>
    public static (DateOnly Day, string Reason)? FirstBlockedDay(
        IReadOnlyCollection<BlockedPeriod> periods,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> holidays,
        int workingDays)
    {
        foreach (var period in periods)
        {
            var last = period.EndDate < endDate ? period.EndDate : endDate;
            for (var day = period.StartDate > startDate ? period.StartDate : startDate; day <= last; day = day.AddDays(1))
            {
                if (WorkWeek.Contains(workingDays, day) && !holidays.Contains(day))
                {
                    return (day, period.Reason);
                }
            }
        }

        return null;
    }

    private static string Describe(BlockedPeriod period)
    {
        return $"from {period.StartDate:yyyy-MM-dd} to {period.EndDate:yyyy-MM-dd} for {period.Department ?? "everybody"} ({period.Reason})";
    }

    private static BlockedPeriodResponse ToResponse(BlockedPeriod period)
    {
        return new BlockedPeriodResponse(period.Id, period.StartDate, period.EndDate, period.Department, period.Reason);
    }
}
