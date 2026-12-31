using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed record AnalyticsRow(
    LeaveType LeaveType,
    DateOnly StartDate,
    decimal Days,
    LeaveRequestStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string Department);

internal interface IAnalyticsRepository
{
    /// <summary>Leave that starts in the year. With a manager only the leave of their team.</summary>
    Task<IReadOnlyList<AnalyticsRow>> ListByStartYearAsync(int year, Guid? managerId, CancellationToken cancellationToken);
}
