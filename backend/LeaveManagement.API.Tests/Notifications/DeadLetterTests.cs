using System.Net;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class DeadLetterTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Day = new(2027, 5, 3);

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task HR_sends_an_event_again_when_the_cause_is_gone()
    {
        var hr = await factory.HrAdminClientAsync();
        var employee = await factory.AddEmployeeAsync();
        var leaveEvent = NewEvent(employee.Id, null);
        // The same event twice is one entry with the newest reason
        await SaveAsync(leaveEvent.ToJson(), new InvalidOperationException("The disk is full"));
        await SaveAsync(leaveEvent.ToJson(), new InvalidOperationException("Outer", new IOException("Still full")));

        var listed = Assert.Single((await (await hr.GetAsync("/api/failed-events")).DataAsync()).GetProperty("items").EnumerateArray());
        Assert.Equal("Approved", listed.GetProperty("type").GetString());
        Assert.Equal("Still full", listed.GetProperty("error").GetString());
        Assert.Equal("2027-05-03", listed.GetProperty("startDate").GetString());

        (await hr.PostAsync($"/api/failed-events/{leaveEvent.Id}/retry", null)).EnsureSuccessStatusCode();

        Assert.Equal(leaveEvent.Id, await factory.QueryAsync(
            db => db.Notifications.Where(n => n.UserId == employee.Id).Select(n => n.Id).SingleAsync()));
        Assert.False(await factory.QueryAsync(db => db.DeadLetters.AnyAsync()));
        Assert.Equal(
            HttpStatusCode.NotFound, (await hr.PostAsync($"/api/failed-events/{leaveEvent.Id}/retry", null)).StatusCode);

        // As if two admins clicked at the same time
        await SaveAsync(leaveEvent.ToJson(), new IOException("Full"));
        (await hr.PostAsync($"/api/failed-events/{leaveEvent.Id}/retry", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, await factory.QueryAsync(db => db.Notifications.CountAsync(n => n.UserId == employee.Id)));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData(null)]
    [InlineData("with \0 inside")]
    public async Task An_event_that_cannot_be_read_stays_until_HR_removes_it(string? payload)
    {
        var hr = await factory.HrAdminClientAsync();
        await SaveAsync(payload, new IOException("Before"));
        await SaveAsync(payload, new IOException("Before"));
        var letter = await factory.QueryAsync(db => db.DeadLetters.SingleAsync());

        var retried = await hr.PostAsync($"/api/failed-events/{letter.Id}/retry", null);

        Assert.Equal(HttpStatusCode.Conflict, retried.StatusCode);
        Assert.Equal("EVENT_FAILED_AGAIN", await retried.ErrorCodeAsync());
        Assert.NotEqual("Before", (await factory.QueryAsync(db => db.DeadLetters.SingleAsync())).Error);
        (await hr.DeleteAsync($"/api/failed-events/{letter.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await hr.DeleteAsync($"/api/failed-events/{letter.Id}")).StatusCode);
    }

    [Fact]
    public async Task An_event_that_still_fails_stays_with_the_new_reason()
    {
        var hr = await factory.HrAdminClientAsync();
        // PostgreSQL cannot store the character 0
        var leaveEvent = NewEvent(Guid.NewGuid(), "\0") with { Type = LeaveEventType.Rejected };
        await SaveAsync(leaveEvent.ToJson(), new IOException(new string('x', 5000)));

        Assert.Equal(
            HttpStatusCode.Conflict, (await hr.PostAsync($"/api/failed-events/{leaveEvent.Id}/retry", null)).StatusCode);

        Assert.Contains("invalid byte sequence", (await factory.QueryAsync(db => db.DeadLetters.SingleAsync())).Error);
    }

    [Fact]
    public async Task The_list_has_pages_and_is_only_for_HR()
    {
        for (var i = 0; i < 3; i++)
        {
            await SaveAsync(NewEvent(Guid.NewGuid(), null).ToJson(), new IOException($"Error {i}"));
        }

        var hr = await factory.HrAdminClientAsync();
        var first = await (await hr.GetAsync("/api/failed-events?limit=2")).DataAsync();
        var second = await (await hr.GetAsync($"/api/failed-events?limit=2&cursor={first.GetProperty("nextCursor").GetString()}")).DataAsync();
        Assert.Equal(
            ["Error 2", "Error 1", "Error 0"],
            first.GetProperty("items").EnumerateArray().Concat(second.GetProperty("items").EnumerateArray())
                .Select(item => item.GetProperty("error").GetString()!));
        Assert.Equal(HttpStatusCode.BadRequest, (await hr.GetAsync("/api/failed-events?limit=0")).StatusCode);

        var manager = factory.ClientFor(await factory.AddManagerAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/failed-events")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/failed-events/{Guid.NewGuid()}/retry", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.DeleteAsync($"/api/failed-events/{Guid.NewGuid()}")).StatusCode);
    }

    private async Task SaveAsync(string? payload, Exception reason)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeadLetterService>().SaveAsync(payload, reason, default);
    }

    private static LeaveEvent NewEvent(Guid employeeId, string? rejectionReason)
    {
        return new LeaveEvent(
            Guid.NewGuid(), LeaveEventType.Approved, Guid.NewGuid(), employeeId, LeaveType.Annual, Day, Day, 30,
            rejectionReason, DateTime.UtcNow);
    }
}
