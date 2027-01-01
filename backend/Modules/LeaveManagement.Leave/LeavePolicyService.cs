using System.Globalization;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed class LeavePolicyService(ILeavePolicyRepository repository) : IRetentionPolicy
{
    public async Task<LeavePolicyResponse> GetAsync(CancellationToken cancellationToken)
    {
        return ToResponse(await repository.GetAsync(cancellationToken));
    }

    public async Task<int> GetNotificationMonthsAsync(CancellationToken cancellationToken)
    {
        return (await repository.GetAsync(cancellationToken)).NotificationRetentionMonths;
    }

    public async Task<LeavePolicyResponse> UpdateAsync(
        Guid hrAdminUserId,
        UpdateLeavePolicyRequest request,
        CancellationToken cancellationToken)
    {
        var policy = await repository.GetForUpdateAsync(cancellationToken);
        var before = Describe(policy);
        policy.DefaultAnnualDays = request.DefaultAnnualDays;
        policy.DefaultSickDays = request.DefaultSickDays;
        policy.AnnualMinNoticeDays = request.AnnualMinNoticeDays;
        policy.SickAttachmentThresholdDays = request.SickAttachmentThresholdDays;
        policy.ProrateFirstYear = request.ProrateFirstYear ?? policy.ProrateFirstYear;
        policy.AttachmentRetentionMonths = request.AttachmentRetentionMonths ?? policy.AttachmentRetentionMonths;
        policy.NotificationRetentionMonths = request.NotificationRetentionMonths ?? policy.NotificationRetentionMonths;
        policy.UpdatedAt = DateTime.UtcNow;
        if (request.CarryOverExpiry is { } expiry)
        {
            policy.SetCarryOverExpiry(expiry.Length == 0 ? null : expiry, DateOnly.FromDateTime(policy.UpdatedAt));
        }

        if (Describe(policy) is var after && after != before)
        {
            repository.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin changed the leave policy from {before} to {after}."));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ToResponse(policy);
    }

    private static string Describe(LeavePolicy policy)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{policy.DefaultAnnualDays:0.#} annual and {policy.DefaultSickDays:0.#} sick days, {policy.AnnualMinNoticeDays} days notice, file from {policy.SickAttachmentThresholdDays:0.#} sick days, {(policy.ProrateFirstYear ? "by month" : "all days")} in the first year, carried-over days expire {(policy.CarryOverExpiry is { } day ? $"after {day}" : "never")}, files kept {Months(policy.AttachmentRetentionMonths)}, notifications kept {Months(policy.NotificationRetentionMonths)}");

        static string Months(int months) => months == 0 ? "forever" : $"{months} months";
    }

    private static LeavePolicyResponse ToResponse(LeavePolicy policy)
    {
        return new LeavePolicyResponse(
            policy.DefaultAnnualDays,
            policy.DefaultSickDays,
            policy.AnnualMinNoticeDays,
            policy.SickAttachmentThresholdDays,
            policy.UpdatedAt,
            policy.ProrateFirstYear,
            policy.CarryOverExpiry,
            policy.AttachmentRetentionMonths,
            policy.NotificationRetentionMonths);
    }
}
