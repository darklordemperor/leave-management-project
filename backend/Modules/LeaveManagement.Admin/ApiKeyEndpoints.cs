using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Admin;

internal static class ApiKeyEndpoints
{
    public static void MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/api-keys").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, IApiKeyService keys, CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ApiResults.Ok(await keys.ListAsync(cancellationToken))
                : ApiResults.Forbidden())
        .WithSummary("List API keys")
        .WithDescription("HR admin-only: returns the keys with which other systems read approved leave, oldest first, and when they were used last. Only the first characters of each key.");

        group.MapPost("/", async (
            CreateApiKeyRequest request,
            ClaimsPrincipal user,
            IApiKeyService keys,
            IActivityRecorder activity,
            ITransactionRunner transactions,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (created, problem) = await transactions.RunAsync(token =>
            {
                activity.AddSettingsChange(user.GetUserId(), $"HR admin added the API key {request.Name?.Trim()}.");
                return keys.CreateAsync(request, token);
            }, cancellationToken);
            return created is not null
                ? ApiResults.Created($"/api/admin/api-keys/{created.ApiKey.Id}", created)
                : ApiResults.BadRequest(problem!, "INVALID_API_KEY_REQUEST");
        })
        .WithSummary("Add an API key")
        .WithDescription("HR admin-only: returns a key with which another system can read approved leave at /api/integration/leave, and nothing else. Nobody can see it again. There can be 20 keys.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            IApiKeyService keys,
            IActivityRecorder activity,
            ITransactionRunner transactions,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var deleted = await transactions.RunAsync(async token =>
            {
                if (await keys.DeleteAsync(id, token) is not { } name)
                {
                    return false;
                }

                await activity.SaveSettingsChangeAsync(
                    user.GetUserId(), $"HR admin deleted the API key {name}.", token);
                return true;
            }, cancellationToken);
            return deleted ? ApiResults.NoData("API key deleted") : ApiResults.NotFound();
        })
        .WithSummary("Delete an API key")
        .WithDescription("HR admin-only: the key stops working at once.");
    }
}
