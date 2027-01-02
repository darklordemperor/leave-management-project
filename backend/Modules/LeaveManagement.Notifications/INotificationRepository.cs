using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal interface INotificationRepository
{
    /// <summary>One entry more than the limit when there is a next page.</summary>
    Task<IReadOnlyList<Notification>> ListByUserAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Returns false when there already is one with this id.</summary>
    Task<bool> AddOnceAsync(Notification notification, CancellationToken cancellationToken);

    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Returns false when the user has no such notification.</summary>
    Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken);

    Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Returns how many there were, read or not.</summary>
    Task<int> DeleteBeforeAsync(DateTime createdBefore, CancellationToken cancellationToken);

    Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Another address than before is not confirmed.</summary>
    Task SavePreferenceAsync(NotificationPreference preference, CancellationToken cancellationToken);

    /// <summary>Who gets a summary and did not get one since these days.</summary>
    /// <param name="dailyBefore">Today.</param>
    /// <param name="weeklyBefore">Monday of this week.</param>
    /// <param name="cancellationToken">Ends the query.</param>
    Task<IReadOnlyList<Guid>> ListDueSummariesAsync(
        DateOnly dailyBefore, DateOnly weeklyBefore, CancellationToken cancellationToken);

    /// <summary>Returns the preference, or null when another instance was faster or it was turned off meanwhile.</summary>
    Task<NotificationPreference?> TakeSummaryAsync(
        Guid userId, DateOnly today, DateOnly weeklyBefore, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the code for an address that is not confirmed, or returns false when the last one was sent after
    /// <paramref name="notAfter"/>. Of simultaneous calls only one succeeds.
    /// </summary>
    Task<bool> TrySaveEmailCodeAsync(
        Guid userId, string emailAddress, string codeHash, DateTime now, DateTime notAfter, CancellationToken cancellationToken);

    /// <summary>Counts the attempt, also of simultaneous calls, and returns whether the code was right.</summary>
    Task<bool> TryConfirmEmailAsync(
        Guid userId, string codeHash, DateTime now, DateTime sentAfter, int maxAttempts, CancellationToken cancellationToken);
}
