using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

/// <summary>What happens to the work of somebody whose account HR deactivates.</summary>
public sealed class DepartureTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    [Fact]
    public async Task Pending_requests_of_an_employee_are_cancelled_and_approved_leave_stays()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(employee);
        var approved = await client.CreateLeaveAsync(Monday);
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{approved}/approve", null)).EnsureSuccessStatusCode();
        var pending = await client.CreateLeaveAsync(Monday.AddDays(1), Monday.AddDays(2));
        Assert.Equal(7, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // The second call changes nothing, so the days come back once
        Assert.Equal(HttpStatusCode.OK, (await DeactivateAsync(employee)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeactivateAsync(employee)).StatusCode);

        var statuses = await factory.QueryAsync(db => db.LeaveRequests
            .Where(r => r.EmployeeId == employee.Id)
            .ToDictionaryAsync(r => r.Id, r => r.Status));
        Assert.Equal(LeaveRequestStatus.Approved, statuses[approved]);
        Assert.Equal(LeaveRequestStatus.Cancelled, statuses[pending]);
        Assert.Equal(9, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        Assert.Equal(1, await factory.QueryAsync(db => db.ActivityLogs.CountAsync(log =>
            log.Action == ActivityAction.UserDeactivated && log.Message.Contains(employee.Username))));
    }

    [Fact]
    public async Task A_manager_with_a_team_needs_a_replacement_who_then_decides()
    {
        var manager = await factory.AddManagerAsync();
        var replacement = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var id = await factory.ClientFor(employee).CreateLeaveAsync(Monday);

        foreach (var refused in new[] { null, manager.Username, "nobody" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await DeactivateAsync(manager, refused)).StatusCode);
        }

        Assert.True(await factory.QueryAsync(db => db.Users.Where(u => u.Id == manager.Id).Select(u => u.IsActive).SingleAsync()));
        Assert.Equal(manager.Id, (await factory.ProfileAsync(employee)).ManagerId);

        Assert.Equal(HttpStatusCode.OK, (await DeactivateAsync(manager, replacement.Username)).StatusCode);

        Assert.Equal(replacement.Id, (await factory.ProfileAsync(employee)).ManagerId);
        var approval = await factory.ClientFor(replacement).PatchAsync($"/api/leave-requests/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
    }

    [Fact]
    public async Task Current_delegations_from_and_to_a_manager_end_and_old_ones_stay()
    {
        var manager = await factory.AddManagerAsync();
        var other = await factory.AddManagerAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var old = Delegation(manager, other, today.AddDays(-9), today.AddDays(-2));
        var unrelated = Delegation(other, await factory.AddManagerAsync(), today, today.AddDays(5));
        await factory.QueryAsync(async db =>
        {
            db.ManagerDelegations.AddRange(
                old,
                unrelated,
                Delegation(manager, other, today, today.AddDays(5)),
                Delegation(other, manager, today.AddDays(3), today.AddDays(5)));
            return await db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.OK, (await DeactivateAsync(manager)).StatusCode);

        var left = await factory.QueryAsync(db => db.ManagerDelegations
            .Where(d => d.ManagerId == manager.Id || d.ManagerId == other.Id)
            .Select(d => d.Id)
            .ToListAsync());
        Assert.Equal(new[] { old.Id, unrelated.Id }.Order(), left.Order());
    }

    private async Task<HttpResponseMessage> DeactivateAsync(User user, string? replacement = null)
    {
        var hr = await factory.HrAdminClientAsync();
        return await hr.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/status", new { isActive = false, replacementManagerUsername = replacement });
    }

    private static ManagerDelegation Delegation(User from, User to, DateOnly start, DateOnly end)
    {
        return new ManagerDelegation
        {
            Id = Guid.NewGuid(),
            ManagerId = from.Id,
            DelegateManagerId = to.Id,
            StartDate = start,
            EndDate = end,
            CreatedAt = DateTime.UtcNow
        };
    }
}
