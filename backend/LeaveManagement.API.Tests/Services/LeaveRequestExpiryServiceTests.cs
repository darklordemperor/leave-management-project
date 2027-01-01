using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Services;

public sealed class LeaveRequestExpiryServiceTests
{
    [Fact]
    public async Task ProcessExpiredRequestsAsync_expires_pending_request_restores_annual_balance_and_saves_an_event()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var employeeId = Guid.NewGuid();
        var leaveRequestId = Guid.NewGuid();

        fixture.DbContext.Users.Add(new User
        {
            Id = employeeId,
            Username = "employee1",
            PasswordHash = "hash",
            Role = UserRole.Employee,
            CreatedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.EmployeeProfiles.Add(new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            UserId = employeeId,
            FirstName = "Ada",
            LastName = "Lovelace",
            Department = "Engineering",
            AnnualLeaveBalance = 4,
            SickLeaveBalance = 5,
            BalanceYear = TestData.BalanceYear,
            JoinedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.LeaveRequests.Add(new LeaveRequest
        {
            Id = leaveRequestId,
            EmployeeId = employeeId,
            LeaveType = LeaveType.Annual,
            StartDate = new DateOnly(2026, 6, 1),
            EndDate = new DateOnly(2026, 6, 3),
            Days = 3,
            Reason = "Family trip",
            Status = LeaveRequestStatus.Pending,
            IdempotencyKey = "annual-expired-1",
            CreatedAt = DateTime.UtcNow.AddDays(-30).AddMinutes(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-30).AddMinutes(-1),
            ExpiresAt = DateTime.UtcNow.AddMinutes(-1)
        });
        await fixture.DbContext.SaveChangesAsync();

        await fixture.Service.ProcessExpiredRequestsAsync(CancellationToken.None);
        fixture.DbContext.ChangeTracker.Clear();

        var request = await fixture.DbContext.LeaveRequests.SingleAsync(request => request.Id == leaveRequestId);
        var profile = await fixture.DbContext.EmployeeProfiles.SingleAsync(profile => profile.UserId == employeeId);
        var saved = await fixture.DbContext.OutboxEvents.SingleAsync();
        var leaveEvent = LeaveEvent.FromJson(saved.Payload);

        Assert.Equal(LeaveRequestStatus.Expired, request.Status);
        Assert.Equal(7, profile.AnnualLeaveBalance);
        Assert.Equal(5, profile.SickLeaveBalance);
        Assert.Null(saved.PublishedAt);
        Assert.Equal(employeeId.ToString(), saved.Key);
        Assert.Equal(saved.EventId, leaveEvent.Id);
        Assert.Equal(LeaveEventType.Expired, leaveEvent.Type);
        Assert.Equal(employeeId, leaveEvent.EmployeeId);
        Assert.Equal(leaveRequestId, leaveEvent.LeaveRequestId);
        Assert.Equal(30, leaveEvent.ExpiryDays);
    }

    [Fact]
    public async Task ProcessExpiredRequestsAsync_restores_sick_balance_for_expired_sick_leave()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var employeeId = Guid.NewGuid();

        fixture.DbContext.Users.Add(new User
        {
            Id = employeeId,
            Username = "employee2",
            PasswordHash = "hash",
            Role = UserRole.Employee,
            CreatedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.EmployeeProfiles.Add(new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            UserId = employeeId,
            FirstName = "Grace",
            LastName = "Hopper",
            Department = "Engineering",
            AnnualLeaveBalance = 10,
            SickLeaveBalance = 2,
            BalanceYear = TestData.BalanceYear,
            JoinedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.LeaveRequests.Add(new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            LeaveType = LeaveType.Sick,
            StartDate = new DateOnly(2026, 7, 8),
            EndDate = new DateOnly(2026, 7, 9),
            Days = 2,
            Reason = "Medical rest",
            Status = LeaveRequestStatus.Pending,
            IdempotencyKey = "sick-expired-1",
            CreatedAt = DateTime.UtcNow.AddDays(-31),
            UpdatedAt = DateTime.UtcNow.AddDays(-31),
            ExpiresAt = DateTime.UtcNow.AddMinutes(-1)
        });
        await fixture.DbContext.SaveChangesAsync();

        await fixture.Service.ProcessExpiredRequestsAsync(CancellationToken.None);
        fixture.DbContext.ChangeTracker.Clear();

        var profile = await fixture.DbContext.EmployeeProfiles.SingleAsync(profile => profile.UserId == employeeId);

        Assert.Equal(10, profile.AnnualLeaveBalance);
        Assert.Equal(4, profile.SickLeaveBalance);
    }

    [Fact]
    public async Task ProcessExpiredRequestsAsync_reports_the_request_expiry_window_in_the_event()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var employeeId = Guid.NewGuid();
        var expiresAt = DateTime.UtcNow.AddMinutes(-1);

        fixture.DbContext.Users.Add(new User
        {
            Id = employeeId,
            Username = "employee3",
            PasswordHash = "hash",
            Role = UserRole.Employee,
            CreatedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.LeaveRequests.Add(new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            LeaveType = LeaveType.Personal,
            StartDate = new DateOnly(2026, 8, 3),
            EndDate = new DateOnly(2026, 8, 3),
            Days = 1,
            Reason = "Errand",
            Status = LeaveRequestStatus.Pending,
            IdempotencyKey = "personal-expired-14d",
            CreatedAt = expiresAt.AddDays(-14),
            UpdatedAt = expiresAt.AddDays(-14),
            ExpiresAt = expiresAt
        });
        await fixture.DbContext.SaveChangesAsync();

        await fixture.Service.ProcessExpiredRequestsAsync(CancellationToken.None);
        fixture.DbContext.ChangeTracker.Clear();

        var saved = await fixture.DbContext.OutboxEvents.SingleAsync();

        Assert.Equal(14, LeaveEvent.FromJson(saved.Payload).ExpiryDays);
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        private readonly LeaveApiFactory factory;
        private readonly AsyncServiceScope scope;

        private TestFixture(LeaveApiFactory factory)
        {
            this.factory = factory;
            scope = factory.Services.CreateAsyncScope();
            DbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Service = ActivatorUtilities.CreateInstance<LeaveRequestExpiryService>(factory.Services);
        }

        public AppDbContext DbContext { get; }
        public LeaveRequestExpiryService Service { get; }

        public static async Task<TestFixture> CreateAsync()
        {
            var factory = new LeaveApiFactory();
            await factory.InitializeAsync();
            return new TestFixture(factory);
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await factory.DisposeAsync();
        }
    }
}
