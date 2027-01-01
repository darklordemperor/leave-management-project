using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class DepartmentEndpoints
{
    public static void MapDepartmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/departments").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, DepartmentService service, CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ApiResults.Ok(await service.ListAsync(cancellationToken))
                : ApiResults.Forbidden())
        .WithSummary("List departments")
        .WithDescription("HR admin-only: returns the departments by name, with how many people are in each.");

        group.MapPost("/", async (
            SaveDepartmentRequest request,
            ClaimsPrincipal user,
            DepartmentService service,
            CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ToResult(await service.CreateAsync(user.GetUserId(), request.Name, cancellationToken), "Department added")
                : ApiResults.Forbidden())
        .WithSummary("Add a department")
        .WithDescription("HR admin-only: adds a department from which people can choose. The first one also takes over the names that profiles have already. Returns 409 DUPLICATE_DEPARTMENT when it exists, also with other upper and lower case.");

        group.MapPut("/{id:guid}", async (
            Guid id,
            SaveDepartmentRequest request,
            ClaimsPrincipal user,
            DepartmentService service,
            CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ToResult(
                    await service.RenameAsync(user.GetUserId(), id, request.Name, cancellationToken), "Department renamed")
                : ApiResults.Forbidden())
        .WithSummary("Rename a department")
        .WithDescription("HR admin-only: renames a department, also for everybody who is in it.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            DepartmentService service,
            CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ToResult(await service.DeleteAsync(user.GetUserId(), id, cancellationToken), "Department deleted")
                : ApiResults.Forbidden())
        .WithSummary("Delete a department")
        .WithDescription("HR admin-only: returns 409 DEPARTMENT_IN_USE as long as somebody is in it, or a period without leave is for it.");
    }

    private static IResult ToResult(LeaveOperationResult result, string done)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Success => ApiResults.NoData(done),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            LeaveOperationStatus.Conflict => ApiResults.Conflict(
                result.Message!, result.Message == DepartmentService.InUse ? "DEPARTMENT_IN_USE" : "DUPLICATE_DEPARTMENT"),
            _ => ApiResults.BadRequest(result.Message!, "INVALID_DEPARTMENT")
        };
    }
}
