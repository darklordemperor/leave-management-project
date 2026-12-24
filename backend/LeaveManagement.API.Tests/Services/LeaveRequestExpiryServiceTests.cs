using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.LeaveRequests;
using LeaveManagement.API.Observability;
using LeaveManagement.API.Services;
using LeaveManagement.API.Tests.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LeaveManagement.API.Tests.Services;

public sealed class LeaveRequestExpiryServiceTests
{
    [Fact]
    public async Task ProcessExpiredRequestsAsync_expires_pending_request_restores_annual_balance_notifies_and_broadcasts()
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
            JoinedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.LeaveRequests.Add(new LeaveRequest
        {
            Id = leaveRequestId,
            EmployeeId = employeeId,
            LeaveType = LeaveType.Annual,
            StartDate = new DateOnly(2026, 6, 1),
            EndDate = new DateOnly(2026, 6, 3),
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
        var notification = await fixture.DbContext.Notifications.SingleAsync();

        Assert.Equal(LeaveRequestStatus.Expired, request.Status);
        Assert.Equal(7, profile.AnnualLeaveBalance);
        Assert.Equal(5, profile.SickLeaveBalance);
        Assert.Equal(employeeId, notification.UserId);
        Assert.Equal(NotificationType.RequestExpired, notification.Type);
        Assert.Equal(leaveRequestId, notification.LeaveRequestId);
        Assert.Equal("Your leave request from 2026-06-01 to 2026-06-03 has expired after 30 days without a response.", notification.Message);

        fixture.Clients.Verify(clients => clients.Group(employeeId.ToString()), Times.Once);
        fixture.ClientProxy.Verify(proxy => proxy.SendCoreAsync(
            "ReceiveNotification",
            It.Is<object[]>(args => args.Length == 1
                                     && IsExpectedPayloadShape(args[0], notification.Id, "RequestExpired", leaveRequestId)),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static bool IsExpectedPayloadShape(object payload, Guid notificationId, string type, Guid leaveRequestId)
    {
        var properties = payload.GetType().GetProperties().ToDictionary(property => property.Name);
        return properties.Count == 6
               && properties.ContainsKey("Id")
               && properties.ContainsKey("Message")
               && properties.ContainsKey("Type")
               && properties.ContainsKey("IsRead")
               && properties.ContainsKey("CreatedAt")
               && properties.ContainsKey("LeaveRequestId")
               && Equals(properties["Id"].GetValue(payload), notificationId)
               && string.Equals(properties["Type"].GetValue(payload)?.ToString(), type, StringComparison.Ordinal)
               && Equals(properties["LeaveRequestId"].GetValue(payload), leaveRequestId);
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
            JoinedAt = DateTime.UtcNow.AddDays(-90)
        });
        fixture.DbContext.LeaveRequests.Add(new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            LeaveType = LeaveType.Sick,
            StartDate = new DateOnly(2026, 7, 8),
            EndDate = new DateOnly(2026, 7, 9),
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
    public async Task ProcessExpiredRequestsAsync_reports_the_request_expiry_window_in_the_notification()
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

        var notification = await fixture.DbContext.Notifications.SingleAsync();

        Assert.Equal("Your leave request from 2026-08-03 to 2026-08-03 has expired after 14 days without a response.", notification.Message);
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        private readonly ServiceProvider serviceProvider;

        private TestFixture(
            ServiceProvider serviceProvider,
            LeaveManagementDbContext dbContext,
            LeaveRequestExpiryService service,
            Mock<IHubClients> clients,
            Mock<IClientProxy> clientProxy)
        {
            this.serviceProvider = serviceProvider;
            DbContext = dbContext;
            Service = service;
            Clients = clients;
            ClientProxy = clientProxy;
        }

        public LeaveManagementDbContext DbContext { get; }
        public LeaveRequestExpiryService Service { get; }
        public Mock<IHubClients> Clients { get; }
        public Mock<IClientProxy> ClientProxy { get; }

        public static async Task<TestFixture> CreateAsync()
        {
            var connectionString = await PostgresServer.CreateDatabaseAsync();

            var services = new ServiceCollection();
            services.AddDbContext<LeaveManagementDbContext>(options => options.UseNpgsql(connectionString));
            services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
            services.AddMetrics();
            services.AddSingleton<LeaveMetrics>();
            services.AddScoped<ITransactionRunner, TransactionRunner>();
            var serviceProvider = services.BuildServiceProvider();

            var dbContext = serviceProvider.GetRequiredService<LeaveManagementDbContext>();

            var clientProxy = new Mock<IClientProxy>();
            clientProxy
                .Setup(proxy => proxy.SendCoreAsync("ReceiveNotification", It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var clients = new Mock<IHubClients>();
            clients
                .Setup(client => client.Group(It.IsAny<string>()))
                .Returns(clientProxy.Object);

            var hubContext = new Mock<IHubContext<NotificationHub>>();
            hubContext.Setup(context => context.Clients).Returns(clients.Object);

            var service = new LeaveRequestExpiryService(
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                hubContext.Object,
                serviceProvider.GetRequiredService<LeaveMetrics>(),
                NullLogger<LeaveRequestExpiryService>.Instance);

            return new TestFixture(serviceProvider, dbContext, service, clients, clientProxy);
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await serviceProvider.DisposeAsync();
        }
    }
}
