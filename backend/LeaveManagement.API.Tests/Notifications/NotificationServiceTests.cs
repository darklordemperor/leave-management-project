using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.Messaging;
using LeaveManagement.API.Notifications;
using LeaveManagement.API.Tests.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class NotificationServiceTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Start = new(2027, 6, 1);
    private readonly Mock<IClientProxy> employeeScreen = new();
    private readonly Mock<IHubClients> clients = new();

    [Theory]
    [InlineData(LeaveEventType.Approved, NotificationType.RequestApproved, "has been approved.")]
    [InlineData(LeaveEventType.Rejected, NotificationType.RequestRejected, "was rejected: Too many people are away.")]
    [InlineData(LeaveEventType.Expired, NotificationType.RequestExpired, "has expired after 14 days without a response.")]
    public async Task The_employee_hears_about_a_decision(LeaveEventType type, NotificationType expected, string ending)
    {
        var leaveEvent = await NewEventAsync(type);

        await NotifyAsync(leaveEvent);

        var saved = await factory.QueryAsync(db => db.Notifications.SingleAsync(n => n.UserId == leaveEvent.EmployeeId));
        Assert.Equal(expected, saved.Type);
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
    public async Task A_message_that_is_too_long_is_cut()
    {
        var leaveEvent = (await NewEventAsync(LeaveEventType.Rejected)) with { RejectionReason = new string('x', 1000) };

        await NotifyAsync(leaveEvent);

        var saved = await factory.QueryAsync(db => db.Notifications.SingleAsync(n => n.UserId == leaveEvent.EmployeeId));
        Assert.Equal(1000, saved.Message.Length);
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
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(employeeScreen.Object);
        var hub = new Mock<IHubContext<NotificationHub>>();
        hub.Setup(h => h.Clients).Returns(clients.Object);

        await factory.QueryAsync(async db =>
        {
            await new NotificationService(new NotificationRepository(db), hub.Object).NotifyAsync(leaveEvent, default);
            return true;
        });
    }
}
