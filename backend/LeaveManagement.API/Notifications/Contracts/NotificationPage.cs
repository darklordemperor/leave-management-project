namespace LeaveManagement.API.Notifications.Contracts;

/// <summary>
/// One page of notifications, unread ones first and then newest first.
/// </summary>
/// <param name="Items">Notifications of this page.</param>
/// <param name="NextCursor">Send it back as the cursor to get the next page. Null on the last page.</param>
/// <param name="UnreadCount">Unread notifications on all pages.</param>
public sealed record NotificationPage(IReadOnlyList<NotificationResponse> Items, string? NextCursor, int UnreadCount);
