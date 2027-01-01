using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class BlockedPeriodEndpoints
{
    public static void MapBlockedPeriodEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/blocked-periods").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, BlockedPeriodService service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.ListAsync(user.GetUserId(), user.GetRole(), cancellationToken)))
        .WithSummary("List days without leave")
        .WithDescription("Returns the periods that are not over yet, by date. Employees and managers get those for everybody and for their department, HR admins get all.");

        group.MapPost("/", async (
            CreateBlockedPeriodRequest request,
            ClaimsPrincipal user,
            BlockedPeriodService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (period, error) = await service.AddAsync(user.GetUserId(), request, cancellationToken);
            return period is null ? ApiResults.BadRequest(error!, "INVALID_BLOCKED_PERIOD") : ApiResults.Ok(period);
        })
        .WithSummary("Block leave on some days")
        .WithDescription("HR admin-only: stops new requests on these days, for everybody or one department. Sick leave and other types outside of the team limit stay possible, and so does leave that HR enters. Leave that exists does not change.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            BlockedPeriodService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.DeleteAsync(user.GetUserId(), id, cancellationToken)
                ? ApiResults.NoData("Leave is possible again")
                : ApiResults.NotFound();
        })
        .WithSummary("Allow leave again")
        .WithDescription("HR admin-only: removes a period without leave.");
    }
}
