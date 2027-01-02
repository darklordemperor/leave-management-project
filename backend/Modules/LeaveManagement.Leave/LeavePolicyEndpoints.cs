using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeavePolicyEndpoints
{
    private const int MaxRetentionMonths = 240;

    public static void MapLeavePolicyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/leave-policy", async (LeavePolicyService service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetAsync(cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Get leave policy")
        .WithDescription("Returns organization-wide leave defaults, advance notice rules, and sick attachment thresholds.");

        app.MapPut("/api/leave-policy", async (
            UpdateLeavePolicyRequest request,
            ClaimsPrincipal user,
            LeavePolicyService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (request.DefaultAnnualDays < 0 || request.DefaultSickDays < 0
                || request.AnnualMinNoticeDays is < 0 or > 365
                || request.SickAttachmentThresholdDays < 0
                || request.AttachmentRetentionMonths is < 0 or > MaxRetentionMonths
                || request.NotificationRetentionMonths is < 0 or > MaxRetentionMonths
                || request.ActivityLogRetentionMonths is < 0 or > MaxRetentionMonths
                || (request.SecondApprovalDays is { } secondApproval && !LeaveTypeService.IsValidBalance(secondApproval))
                || request.CompensatoryDaysValidFor is < 1 or > 365
                || !AreValid(request.ServiceSteps)
                || (request.CarryOverExpiry is { Length: > 0 } expiry && !LeavePolicy.IsMonthAndDay(expiry)))
            {
                return ApiResults.BadRequest("Invalid leave policy values", "INVALID_POLICY");
            }

            return ApiResults.Ok(await service.UpdateAsync(user.GetUserId(), request, cancellationToken));
        })
        .RequireAuthorization()
        .WithSummary("Update leave policy")
        .WithDescription("HR admin-only: updates organization-wide leave policy settings, until when carried-over days can be used (carryOverExpiry such as 03-31, or empty), and how many months files and notifications are kept (0 for always). A date that is over this year counts from the next year on. Also more annual days by years of service, fewer days for part-time staff (both from the next rollover on), from how many days on HR approves leave after the manager (0 for never), how long time off for overtime can be taken, and after how many whole months the activity log moves into files (0 for never).");
    }

    private static bool AreValid(IReadOnlyList<ServiceStepDto>? steps)
    {
        return steps is null
               || (steps.Count <= YearlyDayRules.MaxSteps
                   && steps.DistinctBy(step => step.Years).Count() == steps.Count
                   && steps.All(step => step.Years is >= 1 and <= 60
                                        && step.ExtraDays > 0
                                        && LeaveTypeService.IsValidBalance(step.ExtraDays)));
    }
}
