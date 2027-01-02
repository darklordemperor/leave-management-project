using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

/// <summary>For other systems with an API key. They can only read.</summary>
internal static class IntegrationEndpoints
{
    public static void MapIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/integration/leave", async (
            DateOnly? from,
            DateOnly? to,
            DateTimeOffset? changedSince,
            int? limit,
            string? cursor,
            IIntegrationRepository repository,
            IUserDirectory users,
            CancellationToken cancellationToken) =>
        {
            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var found = await repository.ListAsync(from, to, changedSince?.UtcDateTime, page, cancellationToken);
            var usernames = await users.GetUsernamesAsync(
                [.. found.Select(request => request.EmployeeId).Distinct()], cancellationToken);
            return ApiResults.Ok(Page<IntegrationLeaveResponse>.From(
                [.. found.Select(request => new IntegrationLeaveResponse(
                    request.Id,
                    request.EmployeeId,
                    usernames.GetValueOrDefault(request.EmployeeId),
                    request.LeaveType,
                    request.StartDate,
                    request.EndDate,
                    request.HalfDay.ToString(),
                    request.Days,
                    request.Status.ToString(),
                    request.UpdatedAt))],
                page.Limit,
                leave => new PageCursor(leave.UpdatedAt, leave.Id)));
        })
        .RequireAuthorization(ApiKeyAuthentication.Policy)
        .WithSummary("Read approved leave")
        .WithDescription("For other systems, with an API key of HR in the header X-Api-Key. Returns approved and cancelled leave in the order in which it changed, for the days from and to, or what changed since changedSince (such as 2027-01-31T00:00:00Z). Ask for a few minutes more than since the last time, because a change can appear a moment late.");
    }
}
