using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;
using Microsoft.AspNetCore.SignalR;

namespace LeaveManagement.Notifications;

internal sealed class NotificationService(
    INotificationRepository repository,
    IHubContext<NotificationHub> hubContext,
    INotificationEmailSender emailSender,
    NotificationMetrics metrics,
    ILogger<NotificationService> logger)
{
    private static readonly TimeSpan[] EmailRetryDelays = [TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1)];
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
            UserId = leaveEvent.RecipientUserId ?? leaveEvent.EmployeeId,
            Message = message,
            Type = type,
            IsRead = false,
            CreatedAt = leaveEvent.OccurredAt,
            LeaveRequestId = leaveEvent.LeaveRequestId
        };

        if (await repository.AddOnceAsync(notification, cancellationToken))
        {
            await ShowAsync(notification, cancellationToken);
            await SendEmailIfEnabledAsync(notification, leaveEvent, cancellationToken);
        }
    }

    private async Task SendEmailIfEnabledAsync(
        Notification notification,
        LeaveEvent leaveEvent,
        CancellationToken cancellationToken)
    {
        NotificationPreference? pref;
        try
        {
            pref = await repository.GetPreferenceAsync(notification.UserId, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Could not load email preference for notification {Id}: {Error}", notification.Id, ex.Message);
            metrics.EmailFailed();
            return;
        }

        if (pref is not { EmailEnabled: true, EmailAddress.Length: > 0 })
        {
            return;
        }

        var rendered = NotificationEmailTemplates.Render(leaveEvent, pref.Language);
        if (rendered is not var (subject, plainText, html))
        {
            return;
        }

        for (var attempt = 0; attempt <= EmailRetryDelays.Length; attempt++)
        {
            try
            {
                await emailSender.SendAsync(pref.EmailAddress, subject, plainText, html, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt < EmailRetryDelays.Length)
                {
                    logger.LogWarning(
                        "Email for notification {Id} failed on attempt {Attempt}: {Error}. Retrying...",
                        notification.Id, attempt + 1, ex.Message);
                    await Task.Delay(EmailRetryDelays[attempt], cancellationToken);
                }
                else
                {
                    logger.LogError(
                        ex,
                        "Email for notification {Id} failed after {Attempts} attempts.",
                        notification.Id, attempt + 1);
                    metrics.EmailFailed();
                }
            }
        }
    }

    /// <summary>The notification is saved already, so when this fails the employee sees it the next time they load the page.</summary>
    private async Task ShowAsync(Notification notification, CancellationToken cancellationToken)
    {
        try
        {
            await hubContext.Clients.Group(notification.UserId.ToString()).SendAsync(
                "ReceiveNotification",
                NotificationPayload.FromEntity(notification),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Notification {Id} could not be shown at once: {Error}", notification.Id, ex.Message);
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
            LeaveEventType.Reminder => (
                NotificationType.PendingReminder,
                $"Reminder: a pending {leaveEvent.LeaveType} leave request from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} is waiting for your review."),
            LeaveEventType.CancellationRequested => (
                NotificationType.CancellationRequested,
                $"An employee asks to cancel approved {leaveEvent.LeaveType} leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}."),
            LeaveEventType.CancellationApproved => (
                NotificationType.CancellationApproved,
                $"Your approved leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} has been cancelled, as you asked."),
            LeaveEventType.CancellationDeclined => (
                NotificationType.CancellationDeclined,
                $"Your leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} was not cancelled and stays approved."),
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

    public async Task<NotificationPreferenceResponse> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken)
    {
        var pref = await repository.GetPreferenceAsync(userId, cancellationToken);
        return new NotificationPreferenceResponse(
            pref?.EmailEnabled ?? false,
            pref?.EmailAddress,
            NotificationEmailTemplates.NormalizeLanguage(pref?.Language));
    }

    public async Task<NotificationPreferenceResponse> UpdatePreferenceAsync(
        Guid userId,
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var email = string.IsNullOrWhiteSpace(request.EmailAddress) ? null : request.EmailAddress.Trim();
        var language = NotificationEmailTemplates.NormalizeLanguage(request.Language);
        var pref = new NotificationPreference
        {
            UserId = userId,
            EmailEnabled = request.EmailEnabled,
            EmailAddress = email,
            Language = language,
            UpdatedAt = DateTime.UtcNow
        };
        await repository.SavePreferenceAsync(pref, cancellationToken);
        return new NotificationPreferenceResponse(pref.EmailEnabled, pref.EmailAddress, pref.Language);
    }
}
