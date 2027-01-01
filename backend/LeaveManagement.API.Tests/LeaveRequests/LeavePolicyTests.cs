using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeavePolicyTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(12.5, 30)]
    [InlineData(0, 0)]
    public async Task New_employees_start_with_the_days_of_the_policy(double annual, double sick)
    {
        await SetPolicyAsync((decimal)annual, (decimal)sick, prorate: false);

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username = "policy.user",
            password = "CorrectPassword@123",
            registerKey = await factory.AddInvitationAsync(),
            role = "Employee",
            firstName = "Policy",
            lastName = "User",
            department = "Ops"
        });

        response.EnsureSuccessStatusCode();
        var profile = await factory.QueryAsync(db => db.EmployeeProfiles.SingleAsync(p => p.FirstName == "Policy"));
        Assert.Equal((decimal)annual, profile.AnnualLeaveBalance);
        Assert.Equal((decimal)sick, profile.SickLeaveBalance);
    }

    [Fact]
    public async Task Annual_leave_needs_the_notice_of_the_policy()
    {
        await SetPolicyAsync(notice: 5);
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);

        var tooSoon = await client.RequestLeaveAsync(tomorrow);

        Assert.Equal(HttpStatusCode.BadRequest, tooSoon.StatusCode);
        Assert.Equal("NOTICE_TOO_SHORT", await tooSoon.ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday.AddDays(7))).StatusCode);
    }

    [Fact]
    public async Task Long_sick_leave_is_only_approved_with_a_file()
    {
        await SetPolicyAsync(sickThreshold: 2);
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var managerClient = factory.ClientFor(manager);
        var leaveId = await client.CreateLeaveAsync(Monday, Monday.AddDays(1), "Sick");

        var request = await (await client.GetAsync($"/api/leave-requests/{leaveId}")).DataAsync();
        Assert.True(request.GetProperty("attachmentRequired").GetBoolean());

        var refused = await managerClient.PatchAsync($"/api/leave-requests/{leaveId}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("ATTACHMENT_REQUIRED", await refused.ErrorCodeAsync());

        (await client.UploadAsync(leaveId, "%PDF-1.4"u8.ToArray())).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PatchAsync($"/api/leave-requests/{leaveId}/approve", null)).StatusCode);
    }

    [Theory]
    [InlineData("Sick", 0)]
    [InlineData("Annual", 1)]
    public async Task Short_sick_leave_and_other_leave_need_no_file(string leaveType, int moreDays)
    {
        await SetPolicyAsync(sickThreshold: 2);
        var manager = await factory.AddManagerAsync();
        var leaveId = await factory.ClientFor(await factory.AddEmployeeAsync(manager))
            .CreateLeaveAsync(Monday, Monday.AddDays(moreDays), leaveType);

        var response = await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{leaveId}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Only_HR_admins_change_the_policy()
    {
        var client = factory.ClientFor(await factory.AddManagerAsync());

        var response = await client.PutAsJsonAsync("/api/leave-policy", new { defaultAnnualDays = 99 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task SetPolicyAsync(decimal annual = 10, decimal sick = 5, int notice = 0, decimal sickThreshold = 0, bool prorate = true)
    {
        var admin = await factory.HrAdminClientAsync();
        (await admin.PutAsJsonAsync("/api/leave-policy", new
        {
            defaultAnnualDays = annual,
            defaultSickDays = sick,
            annualMinNoticeDays = notice,
            sickAttachmentThresholdDays = sickThreshold,
            prorateFirstYear = prorate
        })).EnsureSuccessStatusCode();
    }
}
