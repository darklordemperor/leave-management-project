using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;
using LeaveManagement.Shared.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveRequestConcurrencyTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private const int Rounds = 15;
    private static readonly DateOnly Day = new(2027, 3, 1);

    [Fact]
    public async Task Simultaneous_requests_never_spend_more_than_the_balance()
    {
        var employee = await factory.AddEmployeeAsync(annual: 5);
        var client = factory.ClientFor(employee);

        // Monday to Friday of four weeks, because weekends cost nothing
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(day => client.RequestLeaveAsync(Day.AddDays(day / 5 * 7 + day % 5))));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(15, responses.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task Simultaneous_overlapping_requests_create_only_one()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);

        // All of them contain the fifth day, but no two are the same
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(day => client.RequestLeaveAsync(Day.AddDays(day), Day.AddDays(4))));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Approve_and_cancel_at_the_same_time_never_both_succeed()
    {
        var manager = await factory.AddManagerAsync();
        var managerClient = factory.ClientFor(manager);

        for (var round = 0; round < Rounds; round++)
        {
            var employee = await factory.AddEmployeeAsync(manager);
            var client = factory.ClientFor(employee);
            var id = await client.CreateLeaveAsync(Day, Day.AddDays(2));

            var responses = await Task.WhenAll(
                managerClient.PatchAsync($"/api/leave-requests/{id}/approve", null),
                client.PatchAsync($"/api/leave-requests/{id}/cancel", null));

            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            var status = await factory.QueryAsync(db =>
                db.LeaveRequests.Where(request => request.Id == id).Select(request => request.Status).SingleAsync());
            Assert.Equal(
                status == LeaveRequestStatus.Approved ? 7 : 10,
                (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        }
    }

    [Fact]
    public async Task Of_simultaneous_decisions_only_one_counts()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager, annual: 100);
        var client = factory.ClientFor(employee);
        var managerClient = factory.ClientFor(manager);
        var otherClient = factory.ClientFor(await factory.AddManagerAsync());

        for (var round = 0; round < Rounds; round++)
        {
            var url = $"/api/leave-requests/{await client.CreateLeaveAsync(Day.AddDays(round))}";

            var responses = await Task.WhenAll(
                managerClient.PatchAsync($"{url}/approve", null),
                managerClient.PatchAsync($"{url}/approve", null),
                managerClient.PatchAsJsonAsync($"{url}/reject", new { rejectionReason = "Not enough people left" }),
                otherClient.PatchAsync($"{url}/approve", null));

            Assert.Single(responses[..3], response => response.StatusCode == HttpStatusCode.OK);
            Assert.Equal(2, responses[..3].Count(response => response.StatusCode == HttpStatusCode.Conflict));
            Assert.Equal(HttpStatusCode.Forbidden, responses[3].StatusCode);
        }

        // One entry in the log and one event for each request, not two
        var key = employee.Id.ToString();
        Assert.Equal(Rounds, await factory.QueryAsync(db => db.ActivityLogs.CountAsync(log => log.ActorUserId == manager.Id)));
        Assert.Equal(Rounds, await factory.QueryAsync(db => db.OutboxEvents.CountAsync(e =>
            e.Key == key && e.Type != nameof(LeaveEventType.Requested))));
    }

    [Fact]
    public async Task Cancelling_different_requests_at_the_same_time_gives_every_day_back()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var employee = await factory.AddEmployeeAsync();
            var client = factory.ClientFor(employee);
            var first = await client.CreateLeaveAsync(Day, Day.AddDays(2));
            var second = await client.CreateLeaveAsync(Day.AddDays(10), Day.AddDays(13));

            var responses = await Task.WhenAll(
                client.PatchAsync($"/api/leave-requests/{first}/cancel", null),
                client.PatchAsync($"/api/leave-requests/{second}/cancel", null));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        }
    }

    [Fact]
    public async Task Expiry_job_and_cancel_at_the_same_time_give_the_days_back_once()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var employee = await factory.AddEmployeeAsync();
            var client = factory.ClientFor(employee);
            var id = await client.CreateLeaveAsync(Day, Day.AddDays(2));
            await factory.QueryAsync(db => db.LeaveRequests.Where(request => request.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(request => request.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))));

            var job = ActivatorUtilities.CreateInstance<LeaveRequestExpiryService>(factory.Services);
            var cancel = client.PatchAsync($"/api/leave-requests/{id}/cancel", null);
            await Task.WhenAll(cancel, job.ProcessExpiredRequestsAsync(CancellationToken.None));

            var expected = (await cancel).IsSuccessStatusCode ? LeaveRequestStatus.Cancelled : LeaveRequestStatus.Expired;
            var status = await factory.QueryAsync(db =>
                db.LeaveRequests.Where(request => request.Id == id).Select(request => request.Status).SingleAsync());
            Assert.Equal(expected, status);
            Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        }
    }

    [Fact]
    public async Task A_cancelled_request_does_not_block_the_same_days()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        var id = await client.CreateLeaveAsync(Day);
        (await client.PatchAsync($"/api/leave-requests/{id}/cancel", null)).EnsureSuccessStatusCode();

        var again = await client.RequestLeaveAsync(Day);

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task Two_expiry_jobs_at_the_same_time_give_the_days_back_once()
    {
        for (var round = 0; round < Rounds; round++)
        {
            List<Guid> employeeIds = [];
            for (var i = 0; i < 3; i++)
            {
                var employee = await factory.AddEmployeeAsync();
                employeeIds.Add(employee.Id);
                await factory.ClientFor(employee).CreateLeaveAsync(Day, Day.AddDays(2));
            }

            await factory.QueryAsync(db => db.LeaveRequests.Where(request => employeeIds.Contains(request.EmployeeId))
                .ExecuteUpdateAsync(set => set.SetProperty(request => request.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))));

            await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                ActivatorUtilities.CreateInstance<LeaveRequestExpiryService>(factory.Services)
                    .ProcessExpiredRequestsAsync(CancellationToken.None)));

            var balances = await factory.QueryAsync(db => db.EmployeeProfiles
                .Where(profile => employeeIds.Contains(profile.UserId))
                .Select(profile => profile.AnnualLeaveBalance).ToListAsync());
            Assert.Equal([10, 10, 10], balances);
            var keys = employeeIds.Select(id => id.ToString()).ToList();
            Assert.Equal(3, await factory.QueryAsync(db => db.OutboxEvents.CountAsync(
                e => keys.Contains(e.Key) && e.Type == nameof(LeaveEventType.Expired))));
        }
    }

    [Fact]
    public async Task A_deadlock_is_retried_and_loses_nothing()
    {
        var first = await factory.AddEmployeeAsync();
        var second = await factory.AddEmployeeAsync();
        using var bothHoldOneLock = new Barrier(2);
        var attempts = 0;
        var metrics = factory.Services.GetRequiredService<SharedMetrics>();
        var retriesBefore = metrics.TransactionRetries;

        // Against the rule on ILeaveRequestRepository, the two lock in opposite order
        await Task.WhenAll(GiveBothADayAsync(first.Id, second.Id), GiveBothADayAsync(second.Id, first.Id));

        Assert.True(attempts > 2, "PostgreSQL did not end one of the transactions, so nothing was retried");
        Assert.Equal(attempts - 2, metrics.TransactionRetries - retriesBefore);
        Assert.Equal(12, (await factory.ProfileAsync(first)).AnnualLeaveBalance);
        Assert.Equal(12, (await factory.ProfileAsync(second)).AnnualLeaveBalance);

        Task GiveBothADayAsync(Guid lockedFirst, Guid lockedSecond) => Task.Run(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ILeaveRequestRepository>();
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var firstAttempt = true;
            var source = new BalanceChangeSource(lockedFirst, DateTime.UtcNow);
            await transactions.RunAsync(async token =>
            {
                Interlocked.Increment(ref attempts);
                var one = await repository.LockEmployeeProfileAsync(lockedFirst, token);
                if (firstAttempt)
                {
                    firstAttempt = false;
                    bothHoldOneLock.SignalAndWait(TimeSpan.FromSeconds(10), token);
                }

                var other = await repository.LockEmployeeProfileAsync(lockedSecond, token);
                one!.GiveDaysBack(LeaveType.Annual, one.BalanceYear, 1, BalanceChangeReason.LeaveReturned, source);
                other!.GiveDaysBack(LeaveType.Annual, other.BalanceYear, 1, BalanceChangeReason.LeaveReturned, source);
                await repository.SaveChangesAsync(token);
                return true;
            }, CancellationToken.None);
        });
    }

    [Fact]
    public async Task Registering_the_same_username_at_the_same_time_creates_one_account()
    {
        var client = factory.CreateClient();
        var username = $"twin.{Guid.NewGuid():N}";
        var invites = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => factory.AddInvitationAsync()));

        var responses = await Task.WhenAll(invites.Select(code => client.PostAsJsonAsync("/api/auth/register", new
        {
            username,
            password = "Blue-Kettle-42",
            registerKey = code,
            role = "Employee",
            firstName = "Ada",
            lastName = "Lovelace",
            department = "Engineering"
        })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
    }
}
