using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class CancellationTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    [Fact]
    public async Task Approved_leave_stays_until_the_manager_agrees_and_then_the_days_come_back()
    {
        var (manager, employee, id) = await ApprovedLeaveAsync();
        var client = factory.ClientFor(employee);

        Assert.Equal(HttpStatusCode.OK, (await AskAsync(client, id)).StatusCode);

        var asked = await (await client.GetAsync($"/api/leave-requests/{id}")).DataAsync();
        Assert.Equal("Approved", asked.GetProperty("status").GetString());
        Assert.Equal("Trip is off", asked.GetProperty("cancellationReason").GetString());
        Assert.Equal(8, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        var managerClient = factory.ClientFor(manager);
        var list = await (await managerClient.GetAsync("/api/leave-requests?cancellationRequested=true")).DataAsync();
        Assert.Equal(id, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(managerClient, id, "approve")).StatusCode);

        Assert.Equal(LeaveRequestStatus.Cancelled, (await RequestAsync(id)).Status);
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        var events = await EventsAsync(id);
        Assert.Equal(manager.Id, events.Single(e => e.Type == LeaveEventType.CancellationRequested).RecipientUserId);
        Assert.Single(events, e => e.Type == LeaveEventType.CancellationApproved);

        // The days are free again
        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday, Monday.AddDays(1))).StatusCode);
    }

    [Fact]
    public async Task After_a_decline_the_leave_stays_approved_and_the_employee_may_ask_again()
    {
        var (manager, employee, id) = await ApprovedLeaveAsync();
        var client = factory.ClientFor(employee);
        await AskAsync(client, id);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(factory.ClientFor(manager), id, "decline")).StatusCode);

        var request = await RequestAsync(id);
        Assert.Equal(LeaveRequestStatus.Approved, request.Status);
        Assert.Null(request.CancellationRequestedAt);
        Assert.Equal(8, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        Assert.Equal(HttpStatusCode.OK, (await AskAsync(client, id)).StatusCode);
    }

    [Fact]
    public async Task Two_simultaneous_agreements_return_the_days_once()
    {
        var (manager, employee, id) = await ApprovedLeaveAsync();
        await AskAsync(factory.ClientFor(employee), id);
        var client = factory.ClientFor(manager);

        var responses = await Task.WhenAll(
            DecideAsync(client, id, "approve"), DecideAsync(client, id, "approve"), DecideAsync(client, id, "decline"));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var expected = (await RequestAsync(id)).Status == LeaveRequestStatus.Cancelled ? 10 : 8;
        Assert.Equal(expected, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task It_is_refused_for_pending_started_and_already_asked_leave()
    {
        var (_, employee, id) = await ApprovedLeaveAsync();
        var client = factory.ClientFor(employee);
        await AskAsync(client, id);
        Assert.Equal("CANCELLATION_PENDING", await (await AskAsync(client, id)).ErrorCodeAsync());

        var pending = await client.CreateLeaveAsync(Monday.AddDays(2));
        Assert.Equal("INVALID_STATE", await (await AskAsync(client, pending)).ErrorCodeAsync());

        var (manager, started, startedId) = await ApprovedLeaveAsync();
        var startedClient = factory.ClientFor(started);
        await AskAsync(startedClient, startedId);
        await factory.QueryAsync(db => db.LeaveRequests.Where(r => r.Id == startedId).ExecuteUpdateAsync(set =>
            set.SetProperty(r => r.StartDate, DateOnly.FromDateTime(DateTime.UtcNow))));
        Assert.Equal("LEAVE_STARTED", await (await DecideAsync(factory.ClientFor(manager), startedId, "approve")).ErrorCodeAsync());
        await DecideAsync(factory.ClientFor(manager), startedId, "decline");
        Assert.Equal("LEAVE_STARTED", await (await AskAsync(startedClient, startedId)).ErrorCodeAsync());
    }

    [Fact]
    public async Task Without_a_manager_every_HR_admin_is_asked_and_one_of_them_decides()
    {
        var (manager, alone, id) = await ApprovedLeaveAsync();
        await factory.QueryAsync(db => db.EmployeeProfiles.Where(p => p.UserId == alone.Id).ExecuteUpdateAsync(set =>
            set.SetProperty(p => p.ManagerId, (Guid?)null)));

        Assert.Equal(HttpStatusCode.OK, (await AskAsync(factory.ClientFor(alone), id)).StatusCode);

        var events = await factory.QueryAsync(db => db.OutboxEvents.Where(e => e.Key == alone.Id.ToString()).ToListAsync());
        var asked = Assert.Single(events.Select(e => LeaveEvent.FromJson(e.Payload)), e => e.Type == LeaveEventType.CancellationRequested);
        Assert.Equal(IdentityModel.SeedHrAdminId, asked.RecipientUserId);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(factory.ClientFor(manager), id, "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(await factory.HrAdminClientAsync(), id, "approve")).StatusCode);
        Assert.Equal(10, (await factory.ProfileAsync(alone)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task Only_the_owner_asks_and_only_the_manager_of_the_owner_decides()
    {
        var (manager, employee, id) = await ApprovedLeaveAsync();
        var other = await factory.AddManagerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await AskAsync(factory.ClientFor(await factory.AddEmployeeAsync(manager)), id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AskAsync(factory.ClientFor(manager), id)).StatusCode);
        Assert.Equal("INVALID_STATE", await (await DecideAsync(factory.ClientFor(manager), id, "approve")).ErrorCodeAsync());

        await AskAsync(factory.ClientFor(employee), id);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(factory.ClientFor(other), id, "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(factory.ClientFor(employee), id, "approve")).StatusCode);
    }

    private async Task<(User Manager, User Employee, Guid Id)> ApprovedLeaveAsync()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var id = await factory.ClientFor(employee).CreateLeaveAsync(Monday, Monday.AddDays(1));
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{id}/approve", null)).EnsureSuccessStatusCode();
        return (manager, employee, id);
    }

    private static Task<HttpResponseMessage> AskAsync(HttpClient client, Guid id)
    {
        return client.PatchAsJsonAsync($"/api/leave-requests/{id}/request-cancellation", new { reason = " Trip is off " });
    }

    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid id, string decision)
    {
        return client.PatchAsync($"/api/leave-requests/{id}/cancellation/{decision}", null);
    }

    private Task<LeaveRequest> RequestAsync(Guid id)
    {
        return factory.QueryAsync(db => db.LeaveRequests.AsNoTracking().SingleAsync(r => r.Id == id));
    }

    private async Task<List<LeaveEvent>> EventsAsync(Guid id)
    {
        var payloads = await factory.QueryAsync(db => db.Set<OutboxEvent>().Select(e => e.Payload).ToListAsync());
        return [.. payloads.Select(LeaveEvent.FromJson).Where(e => e.LeaveRequestId == id)];
    }
}
