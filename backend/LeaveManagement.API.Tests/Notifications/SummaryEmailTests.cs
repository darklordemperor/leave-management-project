using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class SummaryEmailTests : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    /// <summary>At 8 o'clock in Thailand, and people are away from Tuesday on.</summary>
    private static readonly DateTime Monday = TestData.NextMonday().ToDateTime(new TimeOnly(1, 0), DateTimeKind.Utc);

    private static readonly DateOnly Tuesday = TestData.NextMonday().AddDays(1);

    private readonly LeaveApiFactory factory;
    private readonly WebApplicationFactory<Program> app;
    private readonly Mailbox mailbox = new();

    public SummaryEmailTests(LeaveApiFactory factory)
    {
        this.factory = factory;
        app = factory.WithMailbox(mailbox);
    }

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public async Task DisposeAsync() => await app.DisposeAsync();

    [Fact]
    public async Task A_manager_gets_one_weekly_email_without_types_of_leave()
    {
        var manager = await factory.AddManagerAsync();
        var away = await factory.AddEmployeeAsync(manager, firstName: "Ann");
        var asking = await factory.AddEmployeeAsync(manager, firstName: "Ben");
        var stranger = await factory.AddEmployeeAsync(firstName: "Zoe");
        await ApproveAsync(await factory.ClientFor(away).CreateLeaveAsync(Tuesday, leaveType: "Sick"));
        await factory.ClientFor(asking).CreateLeaveAsync(Tuesday.AddDays(7), Tuesday.AddDays(8));
        await factory.ClientFor(stranger).CreateLeaveAsync(Tuesday);
        await TurnOnAsync(manager, SummaryEmail.Weekly);

        // Two instances, and again later in the week
        await Task.WhenAll(WriteAsync(Monday), WriteAsync(Monday));
        await WriteAsync(Monday.AddDays(1));
        await app.SendWaitingAsync();

        var email = Assert.Single(mailbox.Emails);
        Assert.Equal("boss@example.com", email.Address);
        Assert.Contains("Weekly Leave Summary", email.Subject);
        Assert.Contains($"Leave requests that wait for you: 1\n- Ben Employee, {Tuesday.AddDays(7):yyyy-MM-dd} to", email.Text);
        Assert.Contains($"Away this week: 1\n- Ann Employee, {Tuesday:yyyy-MM-dd}\n", email.Text);
        Assert.Contains("https://leave.example.com/", email.Text);
        Assert.DoesNotContain("Sick", email.Text);
        Assert.DoesNotContain("Zoe", email.Text);

        await WriteAsync(Monday.AddDays(7));
        await app.SendWaitingAsync();
        Assert.Equal(2, mailbox.Emails.Count);
    }

    [Fact]
    public async Task A_daily_email_comes_on_working_days_after_the_hour_and_only_with_news()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager, firstName: "Ann");
        await ApproveAsync(await factory.ClientFor(employee).CreateLeaveAsync(Tuesday));
        await TurnOnAsync(manager, SummaryEmail.Daily, "th");

        Assert.Equal(0, await WriteAsync(Monday));
        Assert.Equal(0, await WriteAsync(Monday.AddDays(1).AddHours(-1)));
        Assert.Equal(1, await WriteAsync(Monday.AddDays(1).AddHours(3)));
        Assert.Equal(0, await WriteAsync(Monday.AddDays(1).AddHours(4)));
        await factory.QueryAsync(db => db.LeaveRequests.ExecuteUpdateAsync(
            set => set.SetProperty(request => request.EndDate, Tuesday.AddDays(10))));
        Assert.Equal(0, await WriteAsync(Monday.AddDays(5)));
        Assert.Equal(0, await WriteAsync(Monday.AddDays(6)));
        Assert.Equal(1, await WriteAsync(Monday.AddDays(7)));

        await app.SendWaitingAsync();
        Assert.Contains("ผู้ที่ลาวันนี้: 1", mailbox.Emails[0].Text);
    }

    [Fact]
    public async Task HR_hears_about_people_without_a_manager_and_long_leave_and_a_stand_in_about_the_other_team()
    {
        var manager = await factory.AddManagerAsync();
        var standIn = await factory.AddManagerAsync();
        var member = await factory.AddEmployeeAsync(manager, firstName: "Ann");
        var single = await factory.AddEmployeeAsync(firstName: "Ben");
        var longLeave = await factory.ClientFor(member).CreateLeaveAsync(Tuesday.AddDays(7));
        await factory.ClientFor(member).CreateLeaveAsync(Tuesday);
        await factory.ClientFor(single).CreateLeaveAsync(Tuesday);
        await factory.QueryAsync(async db =>
        {
            await db.LeaveRequests.Where(request => request.Id == longLeave)
                .ExecuteUpdateAsync(set => set.SetProperty(request => request.ManagerApprovedAt, DateTime.UtcNow));
            db.ManagerDelegations.Add(new ManagerDelegation
            {
                Id = Guid.NewGuid(), ManagerId = manager.Id, DelegateManagerId = standIn.Id,
                StartDate = Tuesday.AddDays(-1), EndDate = Tuesday
            });
            return await db.SaveChangesAsync();
        });
        var admin = await factory.QueryAsync(db => db.Users.SingleAsync(user => user.Id == IdentityModel.SeedHrAdminId));
        await TurnOnAsync(admin, SummaryEmail.Daily, address: "hr@example.com");
        await TurnOnAsync(standIn, SummaryEmail.Daily, address: "standin@example.com");

        Assert.Equal(2, await WriteAsync(Monday));
        await app.SendWaitingAsync();

        var hr = mailbox.Emails.Single(email => email.Address == "hr@example.com").Text;
        Assert.Contains("wait for you: 2", hr);
        Assert.Contains("Ben Employee", hr);
        var other = mailbox.Emails.Single(email => email.Address == "standin@example.com").Text;
        Assert.Contains("wait for you: 1", other);
        Assert.Contains("Ann Employee", other);
    }

    [Fact]
    public async Task Nobody_else_gets_one()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        await factory.ClientFor(employee).CreateLeaveAsync(Tuesday);
        await TurnOnAsync(employee, SummaryEmail.Daily);
        await TurnOnAsync(manager, SummaryEmail.Daily, confirmed: false);

        Assert.Equal(0, await WriteAsync(Monday));
    }

    [Fact]
    public async Task The_choice_is_saved_and_stays_when_another_setting_changes()
    {
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(manager);

        Assert.Equal("INVALID_SUMMARY_EMAIL", await (await SaveAsync("Hourly")).ErrorCodeAsync());
        Assert.Equal("Weekly", (await (await SaveAsync("Weekly")).DataAsync()).GetProperty("summaryEmail").GetString());
        Assert.Equal("Weekly", (await (await SaveAsync(null)).DataAsync()).GetProperty("summaryEmail").GetString());
        Assert.Equal(
            DateOnly.FromDateTime(DateTime.UtcNow),
            (await factory.QueryAsync(db => db.NotificationPreferences.SingleAsync())).LastSummaryOn);

        Task<HttpResponseMessage> SaveAsync(string? summaryEmail) => client.PutAsJsonAsync(
            "/api/notifications/preferences", new { emailEnabled = false, summaryEmail });
    }

    private Task<int> WriteAsync(DateTime now)
    {
        return app.Services.GetRequiredService<SummaryEmailService>().WriteDueAsync(now, CancellationToken.None);
    }

    private Task<int> ApproveAsync(Guid requestId)
    {
        return factory.QueryAsync(db => db.LeaveRequests.Where(request => request.Id == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(request => request.Status, LeaveRequestStatus.Approved)));
    }

    private Task<int> TurnOnAsync(
        User user, SummaryEmail often, string language = "en", string address = "boss@example.com", bool confirmed = true)
    {
        return factory.QueryAsync(db =>
        {
            db.NotificationPreferences.Add(new NotificationPreference
            {
                UserId = user.Id,
                EmailAddress = address,
                EmailConfirmedAt = confirmed ? DateTime.UtcNow : null,
                Language = language,
                SummaryEmail = often,
                LastSummaryOn = Tuesday.AddDays(-7)
            });
            return db.SaveChangesAsync();
        });
    }
}
