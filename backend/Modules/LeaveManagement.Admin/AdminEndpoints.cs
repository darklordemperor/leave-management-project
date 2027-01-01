using System.Security.Claims;
using System.Text;
using LeaveManagement.Admin.Contracts;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Admin;

internal static class AdminEndpoints
{
    public static RouteGroupBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization();

        group.MapGet("/users", async (
            ClaimsPrincipal user,
            AdminService adminService,
            string? q,
            string? role,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var users = await adminService.ListUsersAsync(page, q, role, cancellationToken);
            return ApiResults.Ok(users);
        })
        .WithSummary("List users")
        .WithDescription("HR admin-only endpoint that returns one page of registered users with optional username search (q) and role filter.");

        group.MapPatch("/users/{id:guid}/manager", async (
            Guid id,
            UpdateEmployeeManagerRequest request,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (found, error) = await adminService.UpdateEmployeeManagerAsync(
                user.GetUserId(), id, request.ManagerUsername, cancellationToken);

            if (!found)
            {
                return ApiResults.NotFound();
            }

            return error is not null
                ? ApiResults.BadRequest(error, "INVALID_MANAGER_ASSIGNMENT")
                : ApiResults.NoData("Employee manager updated");
        })
        .WithSummary("Reassign employee manager")
        .WithDescription("HR admin-only endpoint that assigns or clears an employee's manager and logs the change.");

        group.MapPatch("/users/{id:guid}/balance", async (
            Guid id,
            UpdateEmployeeBalanceRequest request,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (found, error) = await adminService.UpdateEmployeeBalanceAsync(
                user.GetUserId(), id, request, cancellationToken);

            if (!found)
            {
                return ApiResults.NotFound();
            }

            return error is not null
                ? ApiResults.BadRequest(error, "INVALID_BALANCE")
                : ApiResults.NoData("Employee leave balance updated");
        })
        .WithSummary("Adjust employee leave balance")
        .WithDescription("HR admin-only endpoint that updates the annual and sick leave balances of an employee or a manager, and optionally those of added leave types by name, and logs the adjustment.");

        group.MapPatch("/users/{id:guid}/profile", async (
            Guid id,
            UpdateUserProfileRequest request,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (found, error) = await adminService.UpdateProfileAsync(user.GetUserId(), id, request, cancellationToken);
            if (!found)
            {
                return ApiResults.NotFound();
            }

            return error is not null
                ? ApiResults.BadRequest(error, "INVALID_PROFILE")
                : ApiResults.NoData("User profile updated");
        })
        .WithSummary("Correct name and department")
        .WithDescription("HR admin-only endpoint that changes the first name, last name, and department of an employee or a manager, and logs the change.");

        group.MapGet("/invitations", async (
            ClaimsPrincipal user,
            IInvitationService invitations,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            return ApiResults.Ok(await invitations.ListAsync(page, cancellationToken));
        })
        .WithSummary("List registration invitations")
        .WithDescription("HR admin-only endpoint that returns one page of issued registration invitations.");

        group.MapPost("/invitations", async (
            CreateInvitationRequest request,
            ClaimsPrincipal user,
            IInvitationService invitations,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var created = await invitations.CreateAsync(user.GetUserId(), request, cancellationToken);
            return ApiResults.Ok(created);
        })
        .WithSummary("Create registration invitation")
        .WithDescription("HR admin-only endpoint that creates a single-use, expiring registration invitation code for a Manager or Employee.");

        group.MapDelete("/invitations/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            IInvitationService invitations,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await invitations.DeleteAsync(id, cancellationToken)
                ? ApiResults.NoData("Invitation revoked")
                : ApiResults.NotFound();
        })
        .WithSummary("Revoke registration invitation")
        .WithDescription("HR admin-only endpoint that deletes an unused registration invitation.");

        group.MapPost("/users/{id:guid}/reset-password", async (
            Guid id,
            AdminResetPasswordRequest request,
            ClaimsPrincipal user,
            IPasswordAdminService passwords,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (found, error) = await passwords.ResetPasswordAsync(id, request.NewPassword, cancellationToken);
            if (!found)
            {
                return ApiResults.NotFound();
            }

            return error is not null
                ? ApiResults.BadRequest(error, "PASSWORD_RESET_FAILED")
                : ApiResults.NoData("User password reset and sessions revoked");
        })
        .WithSummary("Reset user password")
        .WithDescription("HR admin-only endpoint that sets a new password for a user and revokes all of their active refresh tokens.");

        group.MapPatch("/users/{id:guid}/status", async (
            Guid id,
            SetUserStatusRequest request,
            ClaimsPrincipal user,
            IUserAccountAdminService accounts,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (found, error) = await accounts.SetActiveStatusAsync(user.GetUserId(), id, request, cancellationToken);
            if (!found)
            {
                return ApiResults.NotFound();
            }

            return error is not null
                ? ApiResults.BadRequest(error, "USER_STATUS_UPDATE_FAILED")
                : ApiResults.NoData(request.IsActive ? "User account reactivated" : "User account deactivated");
        })
        .WithSummary("Activate or deactivate user account")
        .WithDescription("HR admin-only endpoint that soft-disables or reactivates a user account. Deactivation ends all sessions at once, cancels the pending leave requests of an employee, and ends the delegations of a manager. A manager who has a team needs replacementManagerUsername, who takes it over.");

        group.MapPost("/users/{id:guid}/unlock", async (
            Guid id,
            ClaimsPrincipal user,
            IUserAccountAdminService accounts,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await accounts.UnlockAccountAsync(id, cancellationToken)
                ? ApiResults.NoData("User account unlocked")
                : ApiResults.NotFound();
        })
        .WithSummary("Unlock user account")
        .WithDescription("HR admin-only endpoint that clears failed login attempts and removes any active account lockout.");

        group.MapPost("/users/{id:guid}/two-factor/reset", async (
            Guid id,
            ClaimsPrincipal user,
            IUserAccountAdminService accounts,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (id == user.GetUserId())
            {
                return ApiResults.BadRequest("Turn off your own two-step sign-in in your account settings.", "OWN_TWO_FACTOR");
            }

            return await accounts.ResetTwoFactorAsync(id, cancellationToken)
                ? ApiResults.NoData("Two-step sign-in turned off")
                : ApiResults.NotFound();
        })
        .WithSummary("Turn off two-step sign-in of a user")
        .WithDescription("HR admin-only endpoint for somebody who lost both the phone and the recovery codes. Not for the own account.");

        group.MapGet("/rollovers", async (
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return ApiResults.Ok(await adminService.ListRolloversAsync(cancellationToken));
        })
        .WithSummary("List yearly rollovers")
        .WithDescription("HR admin-only endpoint that lists completed yearly leave balance rollovers.");

        group.MapPost("/rollover", async (
            RunRolloverRequest request,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (request.Year is < 2020 or > 2100
                || request.AnnualEntitlement < 0
                || request.SickEntitlement < 0
                || request.MaxCarryOverDays < 0)
            {
                return ApiResults.BadRequest("Invalid rollover parameters", "INVALID_ROLLOVER");
            }

            var (result, error) = await adminService.RunYearlyRolloverAsync(user.GetUserId(), request, cancellationToken);
            if (error is not null)
            {
                return ApiResults.Conflict(error, "LEAVE_ALREADY_BOOKED");
            }

            return result is null
                ? ApiResults.Conflict($"Yearly rollover for {request.Year} was already completed", "ROLLOVER_ALREADY_COMPLETED")
                : ApiResults.Ok(result);
        })
        .WithSummary("Run yearly leave balance rollover")
        .WithDescription("HR admin-only idempotent operation that starts a leave year for everybody: applies the carry-over cap and the yearly entitlements, without the days that requests already took from that year. Who joined in that year keeps their days. Returns 409 LEAVE_ALREADY_BOOKED when somebody booked more than they would get.");

        group.MapGet("/reports/leave-requests.csv", (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            string? status,
            string? department,
            string? lang,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return Results.Stream(
                stream => adminService.WriteLeaveRequestsCsvAsync(stream, dateFrom, dateTo, status, department, lang, cancellationToken),
                "text/csv; charset=utf-8",
                "leave-requests.csv");
        })
        .WithSummary("Export leave requests CSV")
        .WithDescription("HR admin-only streaming UTF-8 BOM CSV report of leave requests with optional dateFrom, dateTo, status, department, and lang (en|th) filters.");

        group.MapGet("/reports/activity-logs.csv", (
            DateOnly? dateFrom,
            DateOnly? dateTo,
            string? lang,
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return Results.Stream(
                stream => adminService.WriteActivityLogsCsvAsync(stream, dateFrom, dateTo, lang, cancellationToken),
                "text/csv; charset=utf-8",
                "activity-logs.csv");
        })
        .WithSummary("Export activity logs CSV")
        .WithDescription("HR admin-only streaming UTF-8 BOM CSV report of activity logs with optional dateFrom, dateTo, and lang (en|th) filters.");

        group.MapGet("/login-history", async (
            ClaimsPrincipal user,
            ILoginAuditService loginAudit,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            return ApiResults.Ok(await loginAudit.ListLoginHistoryAsync(page, cancellationToken));
        })
        .WithSummary("List login audit history")
        .WithDescription("HR admin-only endpoint that returns one page of login attempts (success, invalid password, or account lockout).");

        group.MapGet("/activity-logs", async (
            ClaimsPrincipal user,
            AdminService adminService,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var logs = await adminService.ListActivityLogsAsync(page, cancellationToken);
            return ApiResults.Ok(logs);
        })
        .WithSummary("List activity logs")
        .WithDescription("HR admin-only endpoint that returns one page of leave request activity, newest first.");

        return group;
    }
}
