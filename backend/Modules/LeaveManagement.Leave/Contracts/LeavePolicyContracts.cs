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
    int NotificationRetentionMonths = 0,
    IReadOnlyList<ServiceStepDto>? ServiceSteps = null,
    bool ScaleByWorkingDays = false,
    decimal SecondApprovalDays = 0,
    int CompensatoryDaysValidFor = 90,
    int ActivityLogRetentionMonths = 0);

/// <summary>More annual days after some years of work.</summary>
/// <param name="Years">Full years on the first day of the leave year.</param>
/// <param name="ExtraDays">Days on top of the normal ones. Only the step with the most years counts.</param>
public sealed record ServiceStepDto(int Years, decimal ExtraDays);

/// <summary>Request to update organization-wide leave policy. What is null stays as it is.</summary>
/// <param name="DefaultAnnualDays">Annual days of a year.</param>
/// <param name="DefaultSickDays">Sick days of a year.</param>
/// <param name="AnnualMinNoticeDays">Days between the request and annual leave.</param>
/// <param name="SickAttachmentThresholdDays">Sick leave of this many days needs a file, or 0 for never.</param>
/// <param name="ProrateFirstYear">Whether who joins gets annual days only for the months that are left.</param>
/// <param name="CarryOverExpiry">Month and day until which carried-over days can be used, such as 03-31, or empty for the whole year.</param>
/// <param name="AttachmentRetentionMonths">Months after the leave until its files are deleted, or 0 for never.</param>
/// <param name="NotificationRetentionMonths">Months until notifications are deleted, or 0 for never.</param>
/// <param name="ServiceSteps">More annual days by years of service, from the next yearly rollover on. Replaces all steps.</param>
/// <param name="ScaleByWorkingDays">Whether who works on fewer than five days gets fewer annual and sick days at the rollover.</param>
/// <param name="SecondApprovalDays">Leave of this many days needs HR after the manager, or 0 for never.</param>
/// <param name="CompensatoryDaysValidFor">Days after the approval in which time off for overtime can be taken.</param>
/// <param name="ActivityLogRetentionMonths">Whole months until the activity log moves into files, or 0 for never.</param>
public sealed record UpdateLeavePolicyRequest(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    bool? ProrateFirstYear = null,
    string? CarryOverExpiry = null,
    int? AttachmentRetentionMonths = null,
    int? NotificationRetentionMonths = null,
    IReadOnlyList<ServiceStepDto>? ServiceSteps = null,
    bool? ScaleByWorkingDays = null,
    decimal? SecondApprovalDays = null,
    int? CompensatoryDaysValidFor = null,
    int? ActivityLogRetentionMonths = null);

/// <summary>How long HR wants to keep the data of other modules.</summary>
public interface IRetentionPolicy
{
    /// <summary>0 when notifications stay forever.</summary>
    Task<int> GetNotificationMonthsAsync(CancellationToken cancellationToken);
}
