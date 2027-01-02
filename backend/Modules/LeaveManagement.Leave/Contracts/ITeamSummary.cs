using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.Leave.Contracts;

/// <summary>Without the type of the leave, which is nobody else's business.</summary>
public sealed record SummaryLeave(string EmployeeName, DateOnly StartDate, DateOnly EndDate);

/// <summary>What somebody who decides about leave should know.</summary>
/// <param name="ToDecide">The requests that wait for them, oldest first, and at most <see cref="MaxNames"/>.</param>
/// <param name="ToDecideCount">How many there are.</param>
/// <param name="Cancellations">How many people ask to cancel approved leave.</param>
/// <param name="Overtime">How many requests for time off for overtime wait.</param>
/// <param name="Away">Approved leave in the period, by date, and at most <see cref="MaxNames"/>.</param>
/// <param name="AwayCount">How many there are.</param>
public sealed record TeamSummary(
    IReadOnlyList<SummaryLeave> ToDecide,
    int ToDecideCount,
    int Cancellations,
    int Overtime,
    IReadOnlyList<SummaryLeave> Away,
    int AwayCount)
{
    public const int MaxNames = 20;

    public bool IsEmpty => ToDecideCount + Cancellations + Overtime + AwayCount == 0;
}

public interface ITeamSummary
{
    /// <summary>
    /// For a manager the own team and those of managers they stand in for, and for an HR admin what HR decides about and
    /// everybody who is away.
    /// </summary>
    Task<TeamSummary> GetAsync(Guid userId, UserRole role, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
