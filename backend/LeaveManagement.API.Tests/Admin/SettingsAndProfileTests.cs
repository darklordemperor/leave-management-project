using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

public sealed class SettingsAndProfileTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Changed_settings_are_logged_with_what_they_were_and_unchanged_ones_are_not()
    {
        var admin = await factory.HrAdminClientAsync();
        object Policy(int annual) => new
        {
            defaultAnnualDays = annual, defaultSickDays = 5, annualMinNoticeDays = 0, sickAttachmentThresholdDays = 0
        };
        object Type(bool isActive) => new
        {
            name = "Study", thaiName = "ลาเรียน", defaultDays = 3, minNoticeDays = 0, attachmentThresholdDays = 0, countsForTeamLimit = true, isActive
        };

        (await admin.PutAsJsonAsync("/api/leave-policy", Policy(12))).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync("/api/leave-policy", Policy(12))).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/leave-types", Type(true))).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync("/api/leave-types/Study", Type(false))).EnsureSuccessStatusCode();
        var holiday = await (await admin.PostAsJsonAsync("/api/public-holidays", new { date = "2027-04-13", name = "Songkran" })).DataAsync();
        (await admin.DeleteAsync($"/api/public-holidays/{holiday.GetProperty("id").GetGuid()}")).EnsureSuccessStatusCode();

        var messages = await factory.QueryAsync(db => db.ActivityLogs
            .Where(log => log.Action == ActivityAction.SettingsChanged).OrderBy(log => log.CreatedAt).Select(log => log.Message).ToListAsync());
        Assert.Collection(
            messages,
            message => Assert.StartsWith("HR admin changed the leave policy from 10 annual and 5 sick days", message),
            message => Assert.StartsWith("HR admin added the leave type Study: ลาเรียน, 3 days", message),
            message => Assert.EndsWith("in the team limit, hidden.", message),
            message => Assert.Equal("HR admin added the public holiday Songkran on 2027-04-13.", message),
            message => Assert.Equal("HR admin deleted the public holiday Songkran on 2027-04-13.", message));
    }

    [Fact]
    public async Task HR_corrects_names_and_departments()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        Task<HttpResponseMessage> ChangeAsync(HttpClient client, Guid id, string firstName) => client.PatchAsJsonAsync(
            $"/api/admin/users/{id}/profile", new { firstName, lastName = " Suk ", department = "Finance" });

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, manager.Id, "Somchai")).StatusCode);

        Assert.Equal("Somchai Suk", (await factory.ProfileAsync(manager)).FullName);
        Assert.Equal("Finance", await factory.QueryAsync(db => db.ManagerProfiles
            .Where(profile => profile.UserId == manager.Id).Select(profile => profile.Department).SingleAsync()));
        Assert.Equal(
            "HR admin changed the profile of Test Manager (Engineering) to Somchai Suk (Finance).",
            await factory.QueryAsync(db => db.ActivityLogs.Select(log => log.Message).SingleAsync()));

        Assert.Equal("INVALID_PROFILE", await (await ChangeAsync(admin, manager.Id, " ")).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await ChangeAsync(admin, Guid.NewGuid(), "Nobody")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ChangeAsync(factory.ClientFor(manager), manager.Id, "Me")).StatusCode);
    }
}
