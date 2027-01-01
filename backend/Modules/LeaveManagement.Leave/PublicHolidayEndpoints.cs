using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class PublicHolidayEndpoints
{
    public static void MapPublicHolidayEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public-holidays").RequireAuthorization();

        group.MapGet("/", async (
            DateOnly? from,
            DateOnly? to,
            TeamService teamService,
            CancellationToken cancellationToken) =>
        {
            if (from is { } start && to is { } end && end < start)
            {
                return ApiResults.BadRequest("End date must be on or after start date", "INVALID_DATE_RANGE");
            }

            var holidays = await teamService.ListHolidaysAsync(from, to, cancellationToken);
            return ApiResults.Ok(holidays);
        })
        .WithSummary("List public holidays")
        .WithDescription("Returns public holidays ordered by date, optionally filtered by from/to dates.");

        group.MapPost("/", async (
            CreatePublicHolidayRequest request,
            ClaimsPrincipal user,
            HolidayService holidayService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > PublicHoliday.MaxNameLength)
            {
                return ApiResults.BadRequest(
                    $"Holiday name is required and must be at most {PublicHoliday.MaxNameLength} characters",
                    "INVALID_HOLIDAY_NAME");
            }

            var created = await holidayService.AddAsync(user.GetUserId(), request, cancellationToken);
            return created is null
                ? ApiResults.Conflict("A public holiday already exists for that date", "DUPLICATE_HOLIDAY")
                : ApiResults.Ok(created);
        })
        .WithSummary("Create a public holiday")
        .WithDescription("HR admin-only: adds a public holiday date excluded from working-day leave deductions and team limits. Pending and approved leave on that day gets the day back.");

        group.MapPost("/import", async (
            IFormFile file,
            ClaimsPrincipal user,
            HolidayService holidayService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (result, error) = await holidayService.ImportAsync(user.GetUserId(), file, cancellationToken);
            return result is null
                ? ApiResults.BadRequest(error!, "INVALID_HOLIDAY_FILE")
                : ApiResults.Ok(result);
        })
        .DisableAntiforgery()
        .WithSummary("Import public holidays")
        .WithDescription("HR admin-only: adds the holidays of a .csv file (date as yyyy-MM-dd, name) or an iCalendar .ics file of at most 1 MB. Dates that are holidays already stay as they are, and nothing is added when a line is wrong. Pending and approved leave on the new holidays gets those days back.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            HolidayService holidayService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await holidayService.DeleteAsync(user.GetUserId(), id, cancellationToken)
                ? ApiResults.NoData("Public holiday deleted")
                : ApiResults.NotFound();
        })
        .WithSummary("Delete a public holiday")
        .WithDescription("HR admin-only: removes a public holiday by ID. Leave that exists keeps its price.");
    }
}
