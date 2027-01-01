namespace LeaveManagement.Leave.Contracts;

/// <summary>Request to set when the employment of somebody ends, or null when it goes on.</summary>
/// <param name="LastWorkingDay">Today or later.</param>
/// <param name="ReplacementManagerUsername">Who takes over the team of a manager then. Without one HR decides about its leave.</param>
public sealed record SetLastWorkingDayRequest(DateOnly? LastWorkingDay, string? ReplacementManagerUsername = null);

/// <param name="LastWorkingDay">The date.</param>
/// <param name="CancelledRequests">Leave after it, which was cancelled.</param>
/// <param name="ShortenedRequests">Leave that now ends on it.</param>
/// <param name="AnnualDaysLeft">What is left of the annual days until then.</param>
/// <param name="AnnualDaysTooMany">Annual days that were used already, but are more than the part of the year. Nothing is deducted for them.</param>
public sealed record LastWorkingDayResponse(
    DateOnly? LastWorkingDay,
    int CancelledRequests,
    int ShortenedRequests,
    decimal AnnualDaysLeft,
    decimal AnnualDaysTooMany);

/// <summary>What happens to leave when somebody leaves.</summary>
public interface ILeavingService
{
    /// <summary>Without a result and an error there is no such user.</summary>
    Task<(LastWorkingDayResponse? Result, string? Error)> SetLastWorkingDayAsync(
        Guid hrAdminUserId,
        Guid userId,
        SetLastWorkingDayRequest request,
        CancellationToken cancellationToken);
}
