using LeaveManagement.API.Api;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.Messaging;
using LeaveManagement.API.Notifications.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace LeaveManagement.API.Notifications;

public sealed class NotificationService(
    INotificationRepository repository,
    IHubContext<NotificationHub> hubContext)
{
    private const int MaxMessageLength = 1000;

    /// <summary>
    /// Tells the employee about a decision on their request. The notification has the id of the event, so an event that
    /// arrives again changes nothing.
    /// </summary>
    public async Task NotifyAsync(LeaveEvent leaveEvent, CancellationToken cancellationToken)
    {
        if (Describe(leaveEvent) is not var (type, message))
        {
            return;
        }

        var notification = new Notification
        {
            Id = leaveEvent.Id,
            UserId = leaveEvent.EmployeeId,
            Message = message.Length > MaxMessageLength ? message[..MaxMessageLength] : message,
            Type = type,
            IsRead = false,
            CreatedAt = leaveEvent.OccurredAt,
            LeaveRequestId = leaveEvent.LeaveRequestId
        };

        if (await repository.AddOnceAsync(notification, cancellationToken))
        {
            await hubContext.Clients.Group(notification.UserId.ToString()).SendAsync(
                "ReceiveNotification",
                NotificationPayload.FromEntity(notification),
                cancellationToken);
        }
    }

    /// <summary>Null for what employees did themselves.</summary>
    private static (NotificationType Type, string Message)? Describe(LeaveEvent leaveEvent)
    {
        var request = $"Your leave request from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}";

        return leaveEvent.Type switch
        {
            LeaveEventType.Approved => (NotificationType.RequestApproved, $"{request} has been approved."),
            LeaveEventType.Rejected => (
                NotificationType.RequestRejected, $"{request} was rejected: {leaveEvent.RejectionReason}"),
            LeaveEventType.Expired => (
                NotificationType.RequestExpired,
                $"{request} has expired after {leaveEvent.ExpiryDays} days without a response."),
            _ => null
        };
    }

    public async Task<NotificationPage> ListOwnAsync(Guid userId, PageRequest request, CancellationToken cancellationToken)
    {
        var notifications = await repository.ListByUserAsync(userId, request, cancellationToken);
        var page = Page<NotificationResponse>.From(
            [.. notifications.Select(notification => new NotificationResponse(
                notification.Id,
                notification.Message,
                notification.Type.ToString(),
                notification.IsRead,
                notification.CreatedAt,
                notification.LeaveRequestId))],
            request.Limit,
            notification => new PageCursor(notification.CreatedAt, notification.Id, notification.IsRead));

        return new NotificationPage(
            page.Items, page.NextCursor, await repository.CountUnreadAsync(userId, cancellationToken));
    }

    public Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        return repository.MarkReadAsync(notificationId, userId, cancellationToken);
    }

    public Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        return repository.MarkAllReadAsync(userId, cancellationToken);
    }
}
