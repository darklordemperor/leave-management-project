using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity;

internal static class TwoFactorEndpoints
{
    public static void MapTwoFactorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/two-factor").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, TwoFactorService service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetStatusAsync(user.GetUserId(), cancellationToken)))
        .WithSummary("Get two-step sign-in status")
        .WithDescription("Returns whether the signed-in user needs a code to sign in, and how many recovery codes are left.");

        group.MapPost("/setup", async (
            SetUpTwoFactorRequest request,
            ClaimsPrincipal user,
            TwoFactorService service,
            CancellationToken cancellationToken) =>
        {
            var (setup, problem) = await service.SetUpAsync(user.GetUserId(), request.CurrentPassword, cancellationToken);
            return setup is null ? Refuse(problem) : ApiResults.Ok(setup);
        })
        .WithSummary("Set up two-step sign-in")
        .WithDescription("Returns a new secret for an authenticator app. Nothing changes at sign-in until it is turned on with a code.");

        group.MapPost("/enable", async (
            EnableTwoFactorRequest request,
            ClaimsPrincipal user,
            TwoFactorService service,
            CancellationToken cancellationToken) =>
        {
            var codes = await service.EnableAsync(user.GetUserId(), request.Code, cancellationToken);
            return codes is null ? Refuse(TwoFactorProblem.WrongCode) : ApiResults.Ok(new TwoFactorEnabledResponse(codes));
        })
        .WithSummary("Turn on two-step sign-in")
        .WithDescription("Needs a code of the authenticator app, and returns 8 recovery codes, which are never shown again.");

        group.MapPost("/disable", async (
            DisableTwoFactorRequest request,
            ClaimsPrincipal user,
            TwoFactorService service,
            CancellationToken cancellationToken) =>
        {
            var problem = await service.DisableAsync(
                user.GetUserId(), request.CurrentPassword, request.Code, cancellationToken);
            return problem is null ? ApiResults.NoData() : Refuse(problem);
        })
        .WithSummary("Turn off two-step sign-in")
        .WithDescription("Needs the password and a code of the app or a recovery code. Wrong codes count like wrong passwords at sign-in.");
    }

    private static IResult Refuse(TwoFactorProblem? problem)
    {
        return problem switch
        {
            TwoFactorProblem.WrongPassword => ApiResults.BadRequest("Current password is incorrect.", "CURRENT_PASSWORD_REQUIRED"),
            TwoFactorProblem.AlreadyOn => ApiResults.Conflict("Two-step sign-in is already on.", "TWO_FACTOR_ALREADY_ON"),
            _ => ApiResults.BadRequest("The code is wrong or expired.", "TWO_FACTOR_INVALID")
        };
    }
}
