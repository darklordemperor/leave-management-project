using System.Globalization;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.AspNetCore.SignalR;

namespace LeaveManagement.Notifications;

internal sealed class NotificationService(
    INotificationRepository repository,
    IHubContext<NotificationHub> hubContext,
    OutgoingMessages outgoing,
    PushService push,
    ITransactionRunner transactions,
    ILogger<NotificationService> logger)
{
    /// <summary>After that the news is old, and it is in the app anyway.</summary>
    private static readonly TimeSpan KeepEmailFor = TimeSpan.FromDays(2);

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
            // Not every event is about a request
            LeaveRequestId = leaveEvent.LeaveRequestId == Guid.Empty ? null : leaveEvent.LeaveRequestId
        };

        // Together, so that no email gets lost when the API stops in between
        var added = await transactions.RunAsync(async token =>
        {
            if (!await repository.AddOnceAsync(notification, token))
            {
                return false;
            }

            await AddEmailIfEnabledAsync(notification, leaveEvent, token);
            await push.AddAsync(notification, token);
            await outgoing.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        if (added)
        {
            await ShowAsync(notification, cancellationToken);
        }
    }

    private async Task AddEmailIfEnabledAsync(
        Notification notification,
        LeaveEvent leaveEvent,
        CancellationToken cancellationToken)
    {
        if (outgoing.CanSendEmail
            && await repository.GetPreferenceAsync(notification.UserId, cancellationToken)
                is { EmailEnabled: true, EmailAddress: { Length: > 0 } address } preference
            && NotificationEmailTemplates.Render(leaveEvent, preference.Language) is { } email)
        {
            outgoing.AddEmail(address, email, DateTime.UtcNow + KeepEmailFor);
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
            LeaveEventType.Recorded => (
                NotificationType.LeaveRecorded,
                $"HR entered approved leave for you from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}."),
            LeaveEventType.RecordCancelled => (
                NotificationType.LeaveRecordCancelled,
                $"HR cancelled the leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} that HR had entered for you."),
            LeaveEventType.DaysReturned => (
                NotificationType.LeaveDaysReturned,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Your leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} costs {leaveEvent.ReturnedDays:0.#} days less, because of a new public holiday.")),
            LeaveEventType.CancelledAfterLastDay => (
                NotificationType.LeaveAfterLastDay,
                $"Your leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd} was cancelled, because it is after your last working day."),
            LeaveEventType.ShortenedToLastDay => (
                NotificationType.LeaveAfterLastDay,
                $"Your leave from {leaveEvent.StartDate:yyyy-MM-dd} now ends on {leaveEvent.EndDate:yyyy-MM-dd}, your last working day."),
            LeaveEventType.CarryOverReminder => (
                NotificationType.CarryOverReminder,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Use {leaveEvent.CarriedOverDays:0.#} annual days of last year by {leaveEvent.EndDate:yyyy-MM-dd}. They expire after that.")),
            LeaveEventType.ForwardedToHr => (
                NotificationType.LeaveForwardedToHr,
                $"Your manager approved your leave request from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}. HR has to approve it too."),
            LeaveEventType.SecondApprovalNeeded => (
                NotificationType.SecondApprovalNeeded,
                $"A manager approved {leaveEvent.LeaveType} leave from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}. HR has to approve it too."),
            LeaveEventType.CommentAdded => (
                NotificationType.CommentAdded,
                $"There is a new comment on the leave request from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}."),
            LeaveEventType.OvertimeRequested => (
                NotificationType.OvertimeRequested,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"An employee asks for {leaveEvent.OvertimeDays:0.#} days off for overtime on {leaveEvent.StartDate:yyyy-MM-dd}.")),
            LeaveEventType.OvertimeApproved => (
                NotificationType.OvertimeApproved,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"You get {leaveEvent.OvertimeDays:0.#} days off for overtime on {leaveEvent.StartDate:yyyy-MM-dd}. Take them by {leaveEvent.EndDate:yyyy-MM-dd}.")),
            LeaveEventType.OvertimeRejected => (
                NotificationType.OvertimeRejected,
                $"Your overtime on {leaveEvent.StartDate:yyyy-MM-dd} was rejected: {leaveEvent.RejectionReason}"),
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
            NotificationEmailTemplates.NormalizeLanguage(pref?.Language),
            pref?.EmailConfirmedAt is not null,
            (pref?.SummaryEmail ?? SummaryEmail.Off).ToString());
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
            SummaryEmail = Enum.TryParse<SummaryEmail>(request.SummaryEmail, ignoreCase: true, out var summary)
                ? summary
                : (await repository.GetPreferenceAsync(userId, cancellationToken))?.SummaryEmail ?? SummaryEmail.Off,
            UpdatedAt = DateTime.UtcNow
        };
        await repository.SavePreferenceAsync(pref, cancellationToken);
        return await GetPreferenceAsync(userId, cancellationToken);
    }
}
