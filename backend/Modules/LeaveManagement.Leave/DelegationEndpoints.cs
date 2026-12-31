using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class DelegationEndpoints
{
    public static void MapDelegationEndpoints(this IEndpointRouteBuilder app)
    {
        var delegations = app.MapGroup("/api/team/delegations").RequireAuthorization();

        delegations.MapGet("/", async (
            ClaimsPrincipal user,
            DelegationService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return ApiResults.Ok(await service.ListAsync(user.GetUserId(), cancellationToken));
        })
        .WithSummary("List manager delegations")
        .WithDescription("Manager-only: lists active and scheduled approval delegations.");

        delegations.MapPost("/", async (
            CreateDelegationRequest request,
            ClaimsPrincipal user,
            DelegationService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var (created, error) = await service.CreateAsync(user.GetUserId(), request, cancellationToken);
            return error is not null
                ? ApiResults.BadRequest(error, "INVALID_DELEGATION")
                : ApiResults.Ok(created!);
        })
        .WithSummary("Create manager delegation")
        .WithDescription("Manager-only: delegates team leave approval authority to another manager for a date range.");

        delegations.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            DelegationService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return await service.DeleteAsync(user.GetUserId(), id, cancellationToken)
                ? ApiResults.NoData("Delegation revoked")
                : ApiResults.NotFound();
        })
        .WithSummary("Revoke manager delegation")
        .WithDescription("Manager-only: deletes a delegation.");
    }
}
