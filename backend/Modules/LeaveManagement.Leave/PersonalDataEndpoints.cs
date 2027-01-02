using System.Security.Claims;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class PersonalDataEndpoints
{
    public static void MapPersonalDataEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/my-data", async (
            ClaimsPrincipal user,
            PersonalDataService service,
            CancellationToken cancellationToken) =>
            Results.Stream(
                await service.CreateAsync(user.GetUserId(), cancellationToken),
                "application/zip",
                "my-leave-data.zip"))
        .RequireAuthorization()
        .WithSummary("Download the own data")
        .WithDescription("Returns a ZIP file with what the system knows about the signed-in user: profile.json, leave-requests.json, balance-history.json, overtime.json, comments.json, drafts.json, and the attached files.");
    }
}
