using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed class LeavePolicyService(ILeavePolicyRepository repository)
{
    public async Task<LeavePolicyResponse> GetAsync(CancellationToken cancellationToken)
    {
        return ToResponse(await repository.GetAsync(cancellationToken));
    }

    public async Task<LeavePolicyResponse> UpdateAsync(
        UpdateLeavePolicyRequest request,
        CancellationToken cancellationToken)
    {
        var policy = await repository.GetForUpdateAsync(cancellationToken);
        policy.DefaultAnnualDays = request.DefaultAnnualDays;
        policy.DefaultSickDays = request.DefaultSickDays;
        policy.AnnualMinNoticeDays = request.AnnualMinNoticeDays;
        policy.SickAttachmentThresholdDays = request.SickAttachmentThresholdDays;
        policy.UpdatedAt = DateTime.UtcNow;
        await repository.SaveChangesAsync(cancellationToken);
        return ToResponse(policy);
    }

    private static LeavePolicyResponse ToResponse(LeavePolicy policy)
    {
        return new LeavePolicyResponse(
            policy.DefaultAnnualDays,
            policy.DefaultSickDays,
            policy.AnnualMinNoticeDays,
            policy.SickAttachmentThresholdDays,
            policy.UpdatedAt);
    }
}
