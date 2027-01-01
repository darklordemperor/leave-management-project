using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using System.Text.Json;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class SecondApprovalTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Long_leave_needs_the_manager_and_then_HR()
    {
        await SetPolicyAsync(new { secondApprovalDays = 3 });
        var admin = await factory.HrAdminClientAsync();
        var (employee, manager) = await AddTeamAsync();
        var id = await factory.ClientFor(employee).CreateLeaveAsync(Monday, Monday.AddDays(2));

        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(admin, id)).StatusCode);
        (await ApproveAsync(manager, id)).EnsureSuccessStatusCode();

        var waiting = await GetAsync(admin, id);
        Assert.Equal("Pending", waiting.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, waiting.GetProperty("managerApprovedAt").ValueKind);
        Assert.Equal("WAITING_FOR_HR", await (await ApproveAsync(manager, id)).ErrorCodeAsync());
        var toDecide = await (await admin.GetAsync("/api/leave-requests?withoutManager=true&status=Pending")).DataAsync();
        Assert.Equal(id, Assert.Single(toDecide.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        (await ApproveAsync(admin, id)).EnsureSuccessStatusCode();
        Assert.Equal("Approved", (await GetAsync(admin, id)).GetProperty("status").GetString());
        var events = (await factory.QueryAsync(db => db.OutboxEvents.OrderBy(e => e.Sequence).Select(e => e.Payload).ToListAsync()))
            .ConvertAll(LeaveEvent.FromJson);
        Assert.Contains(events, e => e.Type == LeaveEventType.ForwardedToHr);
        Assert.Contains(events, e => e.Type == LeaveEventType.SecondApprovalNeeded && e.RecipientUserId == IdentityModel.SeedHrAdminId);
        Assert.Equal(LeaveEventType.Approved, events[^1].Type);

        // Cancelling it later is up to the manager again
        (await factory.ClientFor(employee).PatchAsJsonAsync(
            $"/api/leave-requests/{id}/request-cancellation", new { reason = "Plans changed" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsync($"/api/leave-requests/{id}/cancellation/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Short_leave_and_no_limit_need_the_manager_only()
    {
        var (employee, manager) = await AddTeamAsync();
        var longLeave = await factory.ClientFor(employee).CreateLeaveAsync(Monday, Monday.AddDays(4));
        (await ApproveAsync(manager, longLeave)).EnsureSuccessStatusCode();
        await SetPolicyAsync(new { secondApprovalDays = 3 });
        var shortLeave = await factory.ClientFor(employee).CreateLeaveAsync(Monday.AddDays(7), Monday.AddDays(8));
        (await ApproveAsync(manager, shortLeave)).EnsureSuccessStatusCode();

        var requests = await factory.QueryAsync(db => db.LeaveRequests.ToListAsync());
        Assert.All(requests, request => Assert.Equal(LeaveRequestStatus.Approved, request.Status));
    }

    [Fact]
    public async Task HR_may_reject_and_a_change_starts_again_with_the_manager()
    {
        await SetPolicyAsync(new { secondApprovalDays = 2 });
        var admin = await factory.HrAdminClientAsync();
        var (employee, manager) = await AddTeamAsync();
        var client = factory.ClientFor(employee);
        var id = await client.CreateLeaveAsync(Monday, Monday.AddDays(2));
        (await ApproveAsync(manager, id)).EnsureSuccessStatusCode();

        var version = (await GetAsync(client, id)).GetProperty("version").GetUInt32();
        (await client.PutAsJsonAsync($"/api/leave-requests/{id}", new
        {
            leaveType = "Annual", startDate = Monday, endDate = Monday.AddDays(3), reason = "Longer", version
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(admin, id)).StatusCode);

        (await ApproveAsync(manager, id)).EnsureSuccessStatusCode();
        (await admin.PatchAsJsonAsync($"/api/leave-requests/{id}/reject", new { rejectionReason = "Too long for this month" }))
            .EnsureSuccessStatusCode();
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    private async Task<(User Employee, HttpClient Manager)> AddTeamAsync()
    {
        var manager = await factory.AddManagerAsync();
        return (await factory.AddEmployeeAsync(manager), factory.ClientFor(manager));
    }

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, Guid id)
    {
        return client.PatchAsync($"/api/leave-requests/{id}/approve", null);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, Guid id)
    {
        return await (await client.GetAsync($"/api/leave-requests/{id}")).DataAsync();
    }

    private async Task SetPolicyAsync(object changes)
    {
        var admin = await factory.HrAdminClientAsync();
        var values = JsonSerializer.SerializeToNode(new
        {
            defaultAnnualDays = 10,
            defaultSickDays = 5,
            annualMinNoticeDays = 0,
            sickAttachmentThresholdDays = 0
        })!.AsObject();
        foreach (var (name, value) in JsonSerializer.SerializeToNode(changes)!.AsObject())
        {
            values[name] = value?.DeepClone();
        }

        (await admin.PutAsJsonAsync("/api/leave-policy", values)).EnsureSuccessStatusCode();
    }
}
