using System.Net.Http.Json;
using System.Text;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Services;

/// <summary>Carried-over days that expire, and old data that is deleted.</summary>
public sealed class LeaveMaintenanceServiceTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly int Year = TestData.BalanceYear;

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Carried_over_days_expire_after_one_reminder()
    {
        await SetPolicyAsync(policy => (policy.CarryOverExpiry, policy.CarryOverExpiresFrom) = ("03-31", Year));
        var employee = await AddWithCarriedOverAsync(2.5m);
        var without = await factory.AddEmployeeAsync();

        await NewJob().RunAsync(At(2, 28), default);
        Assert.Equal(0, await CountRemindersAsync(employee));

        await Task.WhenAll(NewJob().RunAsync(At(3, 2), default), NewJob().RunAsync(At(3, 2), default));
        await NewJob().RunAsync(At(3, 31), default);
        Assert.Equal(1, await CountRemindersAsync(employee));
        Assert.Equal(0, await CountRemindersAsync(without));
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        await Task.WhenAll(NewJob().RunAsync(At(4, 1), default), NewJob().RunAsync(At(4, 1), default));

        var profile = await factory.ProfileAsync(employee);
        Assert.Equal((7.5m, 0m), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
        Assert.Equal(10, (await factory.ProfileAsync(without)).AnnualLeaveBalance);
        var change = Assert.Single(await factory.QueryAsync(db =>
            db.LeaveBalanceChanges.Where(c => c.EmployeeProfileId == profile.Id).ToListAsync()));
        Assert.Equal((BalanceChangeReason.CarryOverExpired, -2.5m), (change.Reason, change.Days));
    }

    [Fact]
    public async Task Without_a_date_or_before_its_first_year_nothing_expires()
    {
        var employee = await AddWithCarriedOverAsync(2);
        await NewJob().RunAsync(At(12, 31), default);
        await SetPolicyAsync(policy => (policy.CarryOverExpiry, policy.CarryOverExpiresFrom) = ("03-31", Year + 1));
        await NewJob().RunAsync(At(12, 31), default);

        Assert.Equal(2, (await factory.ProfileAsync(employee)).CarriedOverDaysLeft);
    }

    [Fact]
    public async Task The_reminder_becomes_a_notification_without_a_request()
    {
        var userId = Guid.NewGuid();
        var day = new DateOnly(2027, 3, 31);
        var reminder = new LeaveEvent(
            Guid.NewGuid(), LeaveEventType.CarryOverReminder, Guid.Empty, userId, LeaveType.Annual, day, day, 0, null,
            DateTime.UtcNow, CarriedOverDays: 2.5m);

        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationService>()
            .NotifyAsync(LeaveEvent.FromJson(reminder.ToJson()), default);

        var notification = await factory.QueryAsync(db => db.Notifications.SingleAsync(n => n.UserId == userId));
        Assert.Null(notification.LeaveRequestId);
        Assert.Equal("Use 2.5 annual days of last year by 2027-03-31. They expire after that.", notification.Message);
        Assert.Contains("2.5", NotificationEmailTemplates.Render(reminder, "th")!.Value.PlainText);
    }

    [Fact]
    public async Task Files_of_old_leave_are_deleted_only_when_hr_wants_it()
    {
        var employee = await factory.AddEmployeeAsync(annual: 30);
        var client = factory.ClientFor(employee);
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await client.CreateLeaveAsync(TestData.NextMonday().AddDays(i)));
            (await client.UploadAsync(ids[i], Encoding.ASCII.GetBytes($"%PDF-1.4 {i}"))).EnsureSuccessStatusCode();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await MoveAsync(ids[0], today.AddMonths(-12).AddDays(-1), LeaveRequestStatus.Approved);
        await MoveAsync(ids[1], today.AddMonths(-12).AddDays(1), LeaveRequestStatus.Approved);
        await MoveAsync(ids[2], today.AddMonths(-13), LeaveRequestStatus.Pending);
        var key = await factory.QueryAsync(db =>
            db.LeaveAttachments.Where(a => a.LeaveRequestId == ids[0]).Select(a => a.StorageKey).SingleAsync());
        var storage = factory.Services.GetRequiredService<IAttachmentStorage>();

        await NewJob().RunAsync(DateTime.UtcNow, default);
        Assert.Equal(3, await factory.QueryAsync(db => db.LeaveAttachments.CountAsync()));

        await SetPolicyAsync(policy => policy.AttachmentRetentionMonths = 12);
        await NewJob().RunAsync(DateTime.UtcNow, default);

        var kept = await factory.QueryAsync(db => db.LeaveAttachments.Select(a => a.LeaveRequestId).ToListAsync());
        Assert.Equal(ids[1..].Order(), kept.Order());
        Assert.Null(await storage.OpenReadAsync(key, default));
    }

    [Fact]
    public async Task Old_notifications_are_deleted_only_when_hr_wants_it()
    {
        await factory.QueryAsync(async db =>
        {
            db.Notifications.AddRange(new[] { 1, 7 }.Select(months => new Notification
            {
                Id = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                Message = $"{months}",
                CreatedAt = DateTime.UtcNow.AddMonths(-months)
            }));
            return await db.SaveChangesAsync();
        });
        var job = new NotificationCleanupService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<NotificationCleanupService>.Instance);

        await job.CleanUpAsync(default);
        Assert.Equal(2, await factory.QueryAsync(db => db.Notifications.CountAsync()));

        var hr = await factory.HrAdminClientAsync();
        object Policy(string? expiry, int months) => new
        {
            defaultAnnualDays = 10, defaultSickDays = 5, annualMinNoticeDays = 0, sickAttachmentThresholdDays = 0,
            carryOverExpiry = expiry, notificationRetentionMonths = months
        };
        foreach (var invalid in new[] { Policy("13-01", 6), Policy("3-31", 6), Policy("03-31", -1), Policy(null, 241) })
        {
            Assert.Equal("INVALID_POLICY", await (await hr.PutAsJsonAsync("/api/leave-policy", invalid)).ErrorCodeAsync());
        }

        var saved = await (await hr.PutAsJsonAsync("/api/leave-policy", Policy("03-31", 6))).DataAsync();
        Assert.Equal("03-31", saved.GetProperty("carryOverExpiry").GetString());
        saved = await (await hr.PutAsJsonAsync("/api/leave-policy", Policy(null, 6))).DataAsync();
        Assert.Equal("03-31", saved.GetProperty("carryOverExpiry").GetString());
        saved = await (await hr.PutAsJsonAsync("/api/leave-policy", Policy("", 6))).DataAsync();
        Assert.Equal(System.Text.Json.JsonValueKind.Null, saved.GetProperty("carryOverExpiry").ValueKind);

        await job.CleanUpAsync(default);
        Assert.Equal("1", await factory.QueryAsync(db => db.Notifications.Select(n => n.Message).SingleAsync()));
    }

    private static DateTime At(int month, int day) => new(Year, month, day, 12, 0, 0, DateTimeKind.Utc);

    private async Task<User> AddWithCarriedOverAsync(decimal days)
    {
        var employee = await factory.AddEmployeeAsync();
        await factory.QueryAsync(db => db.EmployeeProfiles.Where(p => p.UserId == employee.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.CarriedOverDaysLeft, days)));
        return employee;
    }

    private Task<int> SetPolicyAsync(Action<LeavePolicy> change)
    {
        return factory.QueryAsync(async db =>
        {
            var policy = await db.LeavePolicies.SingleOrDefaultAsync();
            if (policy is null)
            {
                db.LeavePolicies.Add(policy = new LeavePolicy());
            }

            change(policy);
            return await db.SaveChangesAsync();
        });
    }

    private Task<int> MoveAsync(Guid id, DateOnly day, LeaveRequestStatus status)
    {
        return factory.QueryAsync(db => db.LeaveRequests.Where(r => r.Id == id).ExecuteUpdateAsync(set => set
            .SetProperty(r => r.StartDate, day)
            .SetProperty(r => r.EndDate, day)
            .SetProperty(r => r.Status, status)));
    }

    private Task<int> CountRemindersAsync(User user)
    {
        return factory.QueryAsync(db => db.OutboxEvents.CountAsync(message =>
            message.Key == user.Id.ToString() && message.Type == nameof(LeaveEventType.CarryOverReminder)));
    }

    private LeaveMaintenanceService NewJob()
    {
        return new LeaveMaintenanceService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            factory.Services.GetRequiredService<LeaveMetrics>(),
            NullLogger<LeaveMaintenanceService>.Instance);
    }
}
