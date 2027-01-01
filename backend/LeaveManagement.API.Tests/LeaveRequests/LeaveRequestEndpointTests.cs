using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveRequestEndpointTests : IClassFixture<LeaveApiFactory>
{
    private readonly LeaveApiFactory factory;

    public LeaveRequestEndpointTests(LeaveApiFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Employee_create_request_deducts_balance_and_duplicate_period_returns_conflict()
    {
        await factory.ResetDatabaseAsync();
        var employeeId = await SeedUserAsync("employee.create", "Blue-Kettle-42", UserRole.Employee);
        await SeedEmployeeProfileAsync(employeeId, managerId: null, annualBalance: 10, sickBalance: 5);
        var client = await CreateAuthenticatedClientAsync("employee.create", "Blue-Kettle-42");

        var create = await client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-08-03",
            endDate = "2026-08-05",
            reason = "Family trip"
        });

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await ReadJsonAsync(create);
        Assert.True(created.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("Pending", created.RootElement.GetProperty("data").GetProperty("status").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var profile = await db.EmployeeProfiles.SingleAsync(profile => profile.UserId == employeeId);
        Assert.Equal(7, profile.AnnualLeaveBalance);

        var duplicate = await client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-08-03",
            endDate = "2026-08-05",
            reason = "Same trip"
        });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var duplicateJson = await ReadJsonAsync(duplicate, ensureSuccess: false);
        Assert.False(duplicateJson.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("Duplicate request for same leave period", duplicateJson.RootElement.GetProperty("message").GetString());
        Assert.Equal("DUPLICATE_REQUEST", duplicateJson.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Employee_create_request_rejects_overlap_and_insufficient_balance()
    {
        await factory.ResetDatabaseAsync();
        var employeeId = await SeedUserAsync("employee.sensitive", "Blue-Kettle-42", UserRole.Employee);
        await SeedEmployeeProfileAsync(employeeId, managerId: null, annualBalance: 2, sickBalance: 1);
        var client = await CreateAuthenticatedClientAsync("employee.sensitive", "Blue-Kettle-42");

        var insufficient = await client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-09-01",
            endDate = "2026-09-03",
            reason = "Too many days"
        });
        Assert.Equal((HttpStatusCode)422, insufficient.StatusCode);
        var insufficientJson = await ReadJsonAsync(insufficient, ensureSuccess: false);
        Assert.False(insufficientJson.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("Insufficient leave balance", insufficientJson.RootElement.GetProperty("message").GetString());
        Assert.Equal("INSUFFICIENT_BALANCE", insufficientJson.RootElement.GetProperty("code").GetString());

        await SeedLeaveRequestAsync(employeeId, LeaveType.Personal, new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 12));

        var overlap = await client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Personal",
            startDate = "2026-10-11",
            endDate = "2026-10-13",
            reason = "Overlaps existing"
        });

        Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
        var overlapJson = await ReadJsonAsync(overlap, ensureSuccess: false);
        Assert.False(overlapJson.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("Overlapping request exists", overlapJson.RootElement.GetProperty("message").GetString());
        Assert.Equal("OVERLAPPING_REQUEST", overlapJson.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_requests_scopes_employee_manager_and_hradmin_visibility()
    {
        await factory.ResetDatabaseAsync();
        var managerId = await SeedUserAsync("manager.scope", "Blue-Kettle-42", UserRole.Manager);
        await SeedManagerProfileAsync(managerId);
        var teamEmployeeId = await SeedUserAsync("employee.team", "Blue-Kettle-42", UserRole.Employee);
        await SeedEmployeeProfileAsync(teamEmployeeId, managerId, annualBalance: 10, sickBalance: 5);
        var otherEmployeeId = await SeedUserAsync("employee.other", "Blue-Kettle-42", UserRole.Employee);
        await SeedEmployeeProfileAsync(otherEmployeeId, managerId: null, annualBalance: 10, sickBalance: 5);
        await SeedLeaveRequestAsync(teamEmployeeId, LeaveType.Annual, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 1));
        await SeedLeaveRequestAsync(otherEmployeeId, LeaveType.Sick, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2));

        var employeeClient = await CreateAuthenticatedClientAsync("employee.team", "Blue-Kettle-42");
        var managerClient = await CreateAuthenticatedClientAsync("manager.scope", "Blue-Kettle-42");
        var hrClient = await CreateAuthenticatedClientAsync("hradmin", "Admin@123");

        var employeeList = await ReadJsonAsync(await employeeClient.GetAsync("/api/leave-requests"));
        var managerList = await ReadJsonAsync(await managerClient.GetAsync("/api/leave-requests"));
        var hrList = await ReadJsonAsync(await hrClient.GetAsync("/api/leave-requests"));

        Assert.Single(employeeList.RootElement.GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.Single(managerList.RootElement.GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.Equal(2, hrList.RootElement.GetProperty("data").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Responses_name_the_employee()
    {
        var manager = await factory.AddManagerAsync();
        var anna = factory.ClientFor(await factory.AddEmployeeAsync(manager, firstName: "Anna"));
        var ben = factory.ClientFor(await factory.AddEmployeeAsync(manager, firstName: "Ben"));
        var day = new DateOnly(2027, 3, 1);

        var created = await (await anna.RequestLeaveAsync(day)).DataAsync();
        await ben.CreateLeaveAsync(day);
        await anna.CreateLeaveAsync(day.AddDays(1));

        var team = factory.ClientFor(manager);
        var list = await (await team.GetAsync("/api/leave-requests")).DataAsync();
        var one = await (await team.GetAsync($"/api/leave-requests/{created.GetProperty("id").GetGuid()}")).DataAsync();

        Assert.Equal("Anna Employee", created.GetProperty("employeeName").GetString());
        Assert.Equal("Anna Employee", one.GetProperty("employeeName").GetString());
        Assert.Equal(
            ["Anna Employee", "Ben Employee", "Anna Employee"],
            list.GetProperty("items").EnumerateArray().Select(request => request.GetProperty("employeeName").GetString()));
    }

    [Fact]
    public async Task State_machine_cancel_approve_and_reject_enforces_roles_ownership_and_terminal_states()
    {
        await factory.ResetDatabaseAsync();
        var managerId = await SeedUserAsync("manager.state", "Blue-Kettle-42", UserRole.Manager);
        await SeedManagerProfileAsync(managerId);
        var wrongManagerId = await SeedUserAsync("manager.wrong", "Blue-Kettle-42", UserRole.Manager);
        await SeedManagerProfileAsync(wrongManagerId);
        var employeeId = await SeedUserAsync("employee.state", "Blue-Kettle-42", UserRole.Employee);
        await SeedEmployeeProfileAsync(employeeId, managerId, annualBalance: 4, sickBalance: 5);
        var cancelRequestId = await SeedLeaveRequestAsync(employeeId, LeaveType.Annual, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2));
        var approveRequestId = await SeedLeaveRequestAsync(employeeId, LeaveType.Personal, new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 5), "personal-approve");
        var rejectRequestId = await SeedLeaveRequestAsync(employeeId, LeaveType.Annual, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11), "annual-reject");

        var employeeClient = await CreateAuthenticatedClientAsync("employee.state", "Blue-Kettle-42");
        var managerClient = await CreateAuthenticatedClientAsync("manager.state", "Blue-Kettle-42");
        var wrongManagerClient = await CreateAuthenticatedClientAsync("manager.wrong", "Blue-Kettle-42");

        var cancel = await employeeClient.PatchAsync($"/api/leave-requests/{cancelRequestId}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var cancelAgain = await employeeClient.PatchAsync($"/api/leave-requests/{cancelRequestId}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);
        var cancelAgainJson = await ReadJsonAsync(cancelAgain, ensureSuccess: false);
        Assert.Equal("Request cannot be cancelled in current state", cancelAgainJson.RootElement.GetProperty("message").GetString());

        var wrongApprove = await wrongManagerClient.PatchAsync($"/api/leave-requests/{approveRequestId}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, wrongApprove.StatusCode);

        var approve = await managerClient.PatchAsync($"/api/leave-requests/{approveRequestId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        var reject = await managerClient.PatchAsJsonAsync($"/api/leave-requests/{rejectRequestId}/reject", new
        {
            rejectionReason = "Project coverage is too thin."
        });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var profile = await db.EmployeeProfiles.SingleAsync(profile => profile.UserId == employeeId);
        var rejected = await db.LeaveRequests.SingleAsync(request => request.Id == rejectRequestId);
        var events = (await db.OutboxEvents.OrderBy(e => e.Sequence).ToListAsync())
            .Select(e => LeaveEvent.FromJson(e.Payload)).ToList();

        Assert.Equal(4, profile.AnnualLeaveBalance);
        Assert.Equal(LeaveRequestStatus.Rejected, rejected.Status);
        // One for every change, and none for the attempts that were refused
        Assert.Equal(
            [
                (LeaveEventType.Cancelled, cancelRequestId),
                (LeaveEventType.Approved, approveRequestId),
                (LeaveEventType.Rejected, rejectRequestId)
            ],
            events.Select(e => (e.Type, e.LeaveRequestId)));
        Assert.Equal("Project coverage is too thin.", events[2].RejectionReason);
        Assert.Equal("Project coverage is too thin.", rejected.RejectionReason);
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string username, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var json = await JsonDocument.ParseAsync(await login.Content.ReadAsStreamAsync());
        var accessToken = json.RootElement.GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task<Guid> SeedUserAsync(string username, string password, UserRole role)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var userId = role == UserRole.HRAdmin ? IdentityModel.SeedHrAdminId : Guid.NewGuid();
        var existing = await db.Users.FindAsync(userId);
        if (existing is not null)
        {
            return userId;
        }

        db.Users.Add(new User
        {
            Id = userId,
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = role,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return userId;
    }

    private async Task SeedEmployeeProfileAsync(Guid employeeId, Guid? managerId, int annualBalance, int sickBalance)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        db.EmployeeProfiles.Add(new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            UserId = employeeId,
            FirstName = "Test",
            LastName = "Employee",
            Department = "Engineering",
            ManagerId = managerId,
            AnnualLeaveBalance = annualBalance,
            SickLeaveBalance = sickBalance,
            BalanceYear = TestData.BalanceYear,
            JoinedAt = DateTime.UtcNow.AddMonths(-6)
        });
        await db.SaveChangesAsync();
    }

    private async Task SeedManagerProfileAsync(Guid managerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        db.ManagerProfiles.Add(new ManagerProfile
        {
            Id = Guid.NewGuid(),
            UserId = managerId,
            FirstName = "Test",
            LastName = "Manager",
            Department = "Engineering"
        });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedLeaveRequestAsync(
        Guid employeeId,
        string leaveType,
        DateOnly startDate,
        DateOnly endDate,
        string? idempotencyKey = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var requestId = Guid.NewGuid();
        var days = LeaveRequest.CountWorkingDays(startDate, endDate);
        db.LeaveRequests.Add(new LeaveRequest
        {
            Id = requestId,
            EmployeeId = employeeId,
            LeaveType = leaveType,
            StartDate = startDate,
            EndDate = endDate,
            Days = days,
            Reason = "Seeded request",
            Status = LeaveRequestStatus.Pending,
            IdempotencyKey = idempotencyKey ?? Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30)
        });

        var profile = await db.EmployeeProfiles.SingleAsync(profile => profile.UserId == employeeId);
        if (leaveType == LeaveType.Annual)
        {
            profile.AnnualLeaveBalance -= days;
        }
        else if (leaveType == LeaveType.Sick)
        {
            profile.SickLeaveBalance -= days;
        }

        await db.SaveChangesAsync();
        return requestId;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, bool ensureSuccess = true)
    {
        if (ensureSuccess)
        {
            response.EnsureSuccessStatusCode();
        }

        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }
}
