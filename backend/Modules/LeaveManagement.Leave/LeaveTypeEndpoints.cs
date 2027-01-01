using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveTypeEndpoints
{
    public static void MapLeaveTypeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/leave-types").RequireAuthorization();

        group.MapGet("/", async (LeaveTypeService service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.ListAsync(cancellationToken)))
        .WithSummary("List leave types")
        .WithDescription("Returns the built-in leave types and those that HR added, with their rules. Inactive ones are included, because older requests still have them.");

        group.MapPost("/", async (
            CreateLeaveTypeRequest request,
            ClaimsPrincipal user,
            LeaveTypeService service,
            CancellationToken cancellationToken) =>
        {
            return user.IsRole(UserRole.HRAdmin)
                ? ToResult(await service.CreateAsync(user.GetUserId(), request, cancellationToken))
                : ApiResults.Forbidden();
        })
        .WithSummary("Add a leave type")
        .WithDescription("HR admin-only: adds a leave type with its own rules. With default days it has a balance, and every employee gets those days at once. The English name cannot change later.");

        group.MapPut("/{name}", async (
            string name,
            UpdateLeaveTypeRequest request,
            ClaimsPrincipal user,
            LeaveTypeService service,
            CancellationToken cancellationToken) =>
        {
            return user.IsRole(UserRole.HRAdmin)
                ? ToResult(await service.UpdateAsync(user.GetUserId(), name, request, cancellationToken))
                : ApiResults.Forbidden();
        })
        .WithSummary("Change a leave type")
        .WithDescription("HR admin-only: changes the rules of an added leave type for requests from now on, or hides it from employees. Balances stay as they are. Annual, sick, personal, and compensatory leave follow the leave policy instead.");
    }

    private static IResult ToResult(LeaveOperationResult<LeaveTypeResponse> result)
    {
        var message = result.Message ?? "";
        return result.Status switch
        {
            LeaveOperationStatus.Success => ApiResults.Ok(result.Value),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            LeaveOperationStatus.Conflict => ApiResults.Conflict(message, message switch
            {
                LeaveTypeService.Exists => "DUPLICATE_LEAVE_TYPE",
                LeaveTypeService.BuiltIn => "BUILT_IN_LEAVE_TYPE",
                _ => "INVALID_LEAVE_TYPE"
            }),
            _ => ApiResults.BadRequest(message, "INVALID_LEAVE_TYPE")
        };
    }
}
