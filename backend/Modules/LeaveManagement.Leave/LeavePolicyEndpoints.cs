using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeavePolicyEndpoints
{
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
                || request.SickAttachmentThresholdDays < 0)
            {
                return ApiResults.BadRequest("Invalid leave policy values", "INVALID_POLICY");
            }

            return ApiResults.Ok(await service.UpdateAsync(user.GetUserId(), request, cancellationToken));
        })
        .RequireAuthorization()
        .WithSummary("Update leave policy")
        .WithDescription("HR admin-only: updates organization-wide leave policy settings.");
    }
}
