using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.API.Tests.Api;

public sealed class Phase2FeatureTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Half_day_leave_deducts_half_day_and_appears_on_team_calendar()
    {
        await factory.ResetDatabaseAsync();
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager, annual: 5);
        var empClient = factory.ClientFor(employee);
        var mgrClient = factory.ClientFor(manager);

        // Multi-day half-day is rejected
        var invalid = await empClient.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2027-05-03",
            endDate = "2027-05-04",
            reason = "Half day range",
            halfDay = "Morning"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Single-day Morning half-day costs 0.5 days
        var created = await empClient.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2027-05-03",
            endDate = "2027-05-03",
            reason = "Doctor visit",
            halfDay = "Morning"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var data = await created.DataAsync();
        Assert.Equal(0.5m, data.GetProperty("days").GetDecimal());
        Assert.Equal("Morning", data.GetProperty("halfDay").GetString());
        Assert.Equal(4.5m, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // Appears on team calendar
        var calendar = await mgrClient.GetAsync("/api/team/calendar?from=2027-05-01&to=2027-05-31");
        Assert.Equal(HttpStatusCode.OK, calendar.StatusCode);
        var entries = (await calendar.DataAsync()).GetProperty("entries").EnumerateArray().ToList();
        Assert.Single(entries);
        Assert.Equal("Morning", entries[0].GetProperty("halfDay").GetString());
        Assert.Equal(0.5m, entries[0].GetProperty("days").GetDecimal());
    }

    [Fact]
    public async Task Yearly_rollover_csv_reports_and_user_search_work_for_hr_admin()
    {
        await factory.ResetDatabaseAsync();
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager, annual: 8, sick: 2);
        var empClient = factory.ClientFor(employee);
        await empClient.CreateLeaveAsync(TestData.NextMonday());
        var nextYear = TestData.BalanceYear + 1;

        // Rollover with carry-over cap 5 + 10 annual = 15, sick reset to 5
        var rollover = await admin.PostAsJsonAsync("/api/admin/rollover", new
        {
            year = nextYear,
            annualEntitlement = 10,
            sickEntitlement = 5,
            maxCarryOverDays = 5
        });
        Assert.Equal(HttpStatusCode.OK, rollover.StatusCode);
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal(15m, profile.AnnualLeaveBalance);
        Assert.Equal(5m, profile.SickLeaveBalance);

        // Duplicate rollover for same year returns 409
        var duplicate = await admin.PostAsJsonAsync("/api/admin/rollover", new { year = nextYear });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // User search by role and username
        var search = await admin.GetAsync($"/api/admin/users?q={Uri.EscapeDataString(employee.Username[..10])}&role=Employee");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        var items = (await search.DataAsync()).GetProperty("items").EnumerateArray().ToList();
        Assert.Single(items);
        Assert.Equal(employee.Username, items[0].GetProperty("username").GetString());

        // CSV exports
        var leaveCsv = await admin.GetAsync("/api/admin/reports/leave-requests.csv");
        Assert.Equal(HttpStatusCode.OK, leaveCsv.StatusCode);
        Assert.Equal("text/csv", leaveCsv.Content.Headers.ContentType?.MediaType);
        var leaveText = await leaveCsv.Content.ReadAsStringAsync();
        Assert.Contains("EmployeeName,Department,LeaveType", leaveText);

        var activityCsv = await admin.GetAsync("/api/admin/reports/activity-logs.csv");
        Assert.Equal(HttpStatusCode.OK, activityCsv.StatusCode);
        var activityText = await activityCsv.Content.ReadAsStringAsync();
        Assert.Contains("YearlyRolloverCompleted", activityText);
    }

    [Fact]
    public async Task Password_change_logout_all_admin_reset_and_notification_preferences_work()
    {
        await factory.ResetDatabaseAsync();
        var admin = await factory.HrAdminClientAsync();
        var invite = await factory.AddInvitationAsync(UserRole.Employee);
        var anon = factory.CreateClient();

        var reg = await anon.PostAsJsonAsync("/api/auth/register", new
        {
            username = "pw.user",
            password = "OldPassword@123",
            registerKey = invite,
            role = "Employee",
            firstName = "Pat",
            lastName = "Tester",
            department = "QA"
        });
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        var regData = await reg.DataAsync();
        var accessToken = regData.GetProperty("accessToken").GetString()!;
        var refreshToken = regData.GetProperty("refreshToken").GetString()!;

        var authed = factory.CreateClient();
        authed.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);

        // Notification preferences
        var savePref = await authed.PutAsJsonAsync("/api/notifications/preferences", new
        {
            emailEnabled = true,
            emailAddress = "pat@example.com",
            currentPassword = "OldPassword@123"
        });
        Assert.Equal(HttpStatusCode.OK, savePref.StatusCode);
        var getPref = await authed.GetAsync("/api/notifications/preferences");
        var prefData = await getPref.DataAsync();
        Assert.True(prefData.GetProperty("emailEnabled").GetBoolean());
        Assert.Equal("pat@example.com", prefData.GetProperty("emailAddress").GetString());

        // Change password revokes old refresh token
        var changePw = await authed.PostAsJsonAsync("/api/auth/change-password", new
        {
            currentPassword = "OldPassword@123",
            newPassword = "NewPassword@456"
        });
        Assert.Equal(HttpStatusCode.OK, changePw.StatusCode);

        var oldRefresh = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);

        // Login with new password succeeds
        var loginNew = await anon.PostAsJsonAsync("/api/auth/login", new
        {
            username = "pw.user",
            password = "NewPassword@456"
        });
        Assert.Equal(HttpStatusCode.OK, loginNew.StatusCode);
        var newLoginData = await loginNew.DataAsync();
        var newRefresh = newLoginData.GetProperty("refreshToken").GetString()!;

        // Logout-all revokes new refresh token
        var authed2 = factory.CreateClient();
        authed2.DefaultRequestHeaders.Authorization = new("Bearer", newLoginData.GetProperty("accessToken").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await authed2.PostAsync("/api/auth/logout-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = newRefresh })).StatusCode);

        // HRAdmin reset password
        var userId = (await factory.QueryAsync(db =>
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                db.Users, u => u.Username == "pw.user"))).Id;
        var reset = await admin.PostAsJsonAsync($"/api/admin/users/{userId}/reset-password", new
        {
            newPassword = "AdminReset@789"
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var loginReset = await anon.PostAsJsonAsync("/api/auth/login", new
        {
            username = "pw.user",
            password = "AdminReset@789"
        });
        Assert.Equal(HttpStatusCode.OK, loginReset.StatusCode);
    }
}
