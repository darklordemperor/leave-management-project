using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class NotificationServiceTests : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Start = new(2027, 6, 1);
    private readonly Mock<IClientProxy> employeeScreen = new();
    private readonly Mock<IHubClients> clients = new();
    private readonly LeaveApiFactory factory;

    public NotificationServiceTests(LeaveApiFactory factory)
    {
        this.factory = factory;
        // Once, because a call that runs at the same time as a setup finds nothing
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(employeeScreen.Object);
    }

    [Theory]
    [InlineData(LeaveEventType.Approved, "RequestApproved", "has been approved.")]
    [InlineData(LeaveEventType.Rejected, "RequestRejected", "was rejected: Too many people are away.")]
    [InlineData(LeaveEventType.Expired, "RequestExpired", "has expired after 14 days without a response.")]
    public async Task The_employee_hears_about_a_decision(LeaveEventType type, string expected, string ending)
    {
        var leaveEvent = await NewEventAsync(type);

        await NotifyAsync(leaveEvent);

        var saved = await factory.QueryAsync(db => db.Notifications.SingleAsync(n => n.UserId == leaveEvent.EmployeeId));
        Assert.Equal(expected, saved.Type.ToString());
        Assert.Equal($"Your leave request from 2027-06-01 to 2027-06-03 {ending}", saved.Message);
        Assert.Equal(leaveEvent.LeaveRequestId, saved.LeaveRequestId);
        Assert.False(saved.IsRead);

        clients.Verify(c => c.Group(leaveEvent.EmployeeId.ToString()), Times.Once);
        employeeScreen.Verify(screen => screen.SendCoreAsync(
            "ReceiveNotification",
            It.Is<object?[]>(args => args.Length == 1 && ((NotificationPayload)args[0]!).Id == saved.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task An_event_that_arrives_twice_notifies_once()
    {
        var leaveEvent = await NewEventAsync(LeaveEventType.Approved);

        await Task.WhenAll(NotifyAsync(leaveEvent), NotifyAsync(leaveEvent));
        await NotifyAsync(leaveEvent);

        Assert.Equal(1, await factory.QueryAsync(db => db.Notifications.CountAsync(n => n.UserId == leaveEvent.EmployeeId)));
        Assert.Single(employeeScreen.Invocations);
    }

    [Theory]
    [InlineData(LeaveEventType.Requested)]
    [InlineData(LeaveEventType.Updated)]
    [InlineData(LeaveEventType.Cancelled)]
    public async Task Employees_hear_nothing_about_their_own_changes(LeaveEventType type)
    {
        var leaveEvent = await NewEventAsync(type);

        await NotifyAsync(leaveEvent);

        Assert.False(await factory.QueryAsync(db => db.Notifications.AnyAsync(n => n.UserId == leaveEvent.EmployeeId)));
        Assert.Empty(employeeScreen.Invocations);
    }

    [Fact]
    public async Task The_longest_rejection_reason_arrives_completely()
    {
        var reason = new string('x', 1000);
        var leaveEvent = (await NewEventAsync(LeaveEventType.Rejected)) with { RejectionReason = reason };

        await NotifyAsync(leaveEvent);

        var saved = await factory.QueryAsync(db => db.Notifications.SingleAsync(n => n.UserId == leaveEvent.EmployeeId));
        Assert.EndsWith(reason, saved.Message);
    }

    [Fact]
    public async Task A_notification_is_saved_even_when_it_cannot_be_shown_at_once()
    {
        var leaveEvent = await NewEventAsync(LeaveEventType.Approved);
        employeeScreen
            .Setup(screen => screen.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Redis is away"));

        await NotifyAsync(leaveEvent);

        Assert.Equal(1, await factory.QueryAsync(db => db.Notifications.CountAsync(n => n.UserId == leaveEvent.EmployeeId)));
    }

    private async Task<LeaveEvent> NewEventAsync(LeaveEventType type)
    {
        var employee = await factory.AddEmployeeAsync();
        var requestId = await factory.ClientFor(employee).CreateLeaveAsync(Start, Start.AddDays(2));
        return new LeaveEvent(
            Guid.NewGuid(), type, requestId, employee.Id, LeaveType.Annual, Start, Start.AddDays(2), 14,
            type == LeaveEventType.Rejected ? "Too many people are away." : null, DateTime.UtcNow);
    }

    private async Task NotifyAsync(LeaveEvent leaveEvent)
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        hub.Setup(h => h.Clients).Returns(clients.Object);

        await factory.QueryAsync(async db =>
        {
            await new NotificationService(
                new NotificationRepository(db),
                hub.Object,
                Mock.Of<INotificationEmailSender>(),
                factory.Services.GetRequiredService<NotificationMetrics>(),
                NullLogger<NotificationService>.Instance).NotifyAsync(leaveEvent, default);
            return true;
        });
    }
}
