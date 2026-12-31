using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Services;

public sealed class LeaveRequestReminderServiceTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Each_reminder_is_sent_once()
    {
        await AddPendingAsync(1, TimeSpan.FromHours(60));
        await AddPendingAsync(1, TimeSpan.FromHours(1));

        Assert.Equal(1, await NewJob().SendRemindersAsync(default));
        Assert.Equal(0, await NewJob().SendRemindersAsync(default));
    }

    [Fact]
    public async Task Requests_that_were_reminded_do_not_keep_others_from_it()
    {
        await AddPendingAsync(200, TimeSpan.FromHours(100));
        Assert.Equal(200, await NewJob().SendRemindersAsync(default));

        var late = await AddPendingAsync(1, TimeSpan.FromHours(50));

        Assert.Equal(1, await NewJob().SendRemindersAsync(default));
        Assert.True(await factory.QueryAsync(db => db.LeaveReminders.AnyAsync(r => r.LeaveRequestId == late)));
    }

    [Fact]
    public async Task One_run_reminds_of_more_than_one_batch()
    {
        await AddPendingAsync(205, TimeSpan.FromHours(100));

        Assert.Equal(205, await NewJob().SendRemindersAsync(default));
    }

    [Fact]
    public async Task Two_instances_at_the_same_time_send_each_reminder_once()
    {
        await AddPendingAsync(30, TimeSpan.FromHours(60));

        var sent = await Task.WhenAll(NewJob().SendRemindersAsync(default), NewJob().SendRemindersAsync(default));

        Assert.Equal(30, sent.Sum());
        Assert.Equal(30, await factory.QueryAsync(db => db.LeaveReminders.CountAsync()));
    }

    private LeaveRequestReminderService NewJob()
    {
        return new LeaveRequestReminderService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<LeaveRequestReminderService>.Instance);
    }

    /// <summary>Returns the id of the last one.</summary>
    private async Task<Guid> AddPendingAsync(int count, TimeSpan age)
    {
        var employee = await factory.AddEmployeeAsync(await factory.AddManagerAsync());
        var created = DateTime.UtcNow - age;
        var id = Guid.Empty;
        await factory.QueryAsync(async db =>
        {
            for (var i = 0; i < count; i++)
            {
                id = Guid.NewGuid();
                var day = TestData.NextMonday().AddDays(i);
                db.LeaveRequests.Add(new LeaveRequest
                {
                    Id = id,
                    EmployeeId = employee.Id,
                    LeaveType = LeaveType.Personal,
                    StartDate = day,
                    EndDate = day,
                    Days = 1,
                    Reason = "Waiting",
                    Status = LeaveRequestStatus.Pending,
                    IdempotencyKey = id.ToString("N"),
                    CreatedAt = created,
                    UpdatedAt = created,
                    ExpiresAt = created.AddDays(30)
                });
            }

            return await db.SaveChangesAsync();
        });
        return id;
    }
}
