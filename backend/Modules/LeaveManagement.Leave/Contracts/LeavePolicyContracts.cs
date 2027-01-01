namespace LeaveManagement.Leave.Contracts;

/// <summary>Configurable organization-wide leave policy.</summary>
public sealed record LeavePolicyResponse(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    DateTime UpdatedAt,
    bool ProrateFirstYear = true,
    string? CarryOverExpiry = null,
    int AttachmentRetentionMonths = 0,
    int NotificationRetentionMonths = 0);

/// <summary>Request to update organization-wide leave policy. What is null stays as it is.</summary>
/// <param name="DefaultAnnualDays">Annual days of a year.</param>
/// <param name="DefaultSickDays">Sick days of a year.</param>
/// <param name="AnnualMinNoticeDays">Days between the request and annual leave.</param>
/// <param name="SickAttachmentThresholdDays">Sick leave of this many days needs a file, or 0 for never.</param>
/// <param name="ProrateFirstYear">Whether who joins gets annual days only for the months that are left.</param>
/// <param name="CarryOverExpiry">Month and day until which carried-over days can be used, such as 03-31, or empty for the whole year.</param>
/// <param name="AttachmentRetentionMonths">Months after the leave until its files are deleted, or 0 for never.</param>
/// <param name="NotificationRetentionMonths">Months until notifications are deleted, or 0 for never.</param>
public sealed record UpdateLeavePolicyRequest(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    bool? ProrateFirstYear = null,
    string? CarryOverExpiry = null,
    int? AttachmentRetentionMonths = null,
    int? NotificationRetentionMonths = null);

/// <summary>How long HR wants to keep the data of other modules.</summary>
public interface IRetentionPolicy
{
    /// <summary>0 when notifications stay forever.</summary>
    Task<int> GetNotificationMonthsAsync(CancellationToken cancellationToken);
}
