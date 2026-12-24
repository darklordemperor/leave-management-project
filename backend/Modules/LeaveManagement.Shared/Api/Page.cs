using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace LeaveManagement.Shared.Api;

/// <summary>
/// One page of a list that starts with the newest entry.
/// </summary>
/// <param name="Items">Entries of this page.</param>
/// <param name="NextCursor">Send it back as the cursor to get the next page. Null on the last page.</param>
/// <typeparam name="T">Type of an entry.</typeparam>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor)
{
    /// <summary>Expects one entry more than fits, when there is a next page.</summary>
    public static Page<T> From(IReadOnlyList<T> found, int limit, Func<T, PageCursor> cursorOf)
    {
        return found.Count > limit
            ? new Page<T>([.. found.Take(limit)], cursorOf(found[limit - 1]).ToString())
            : new Page<T>(found, null);
    }
}

/// <summary>
/// The last entry of a page. The next page continues after it, so a late page is as fast as the first one, and new
/// entries do not move the others to another page. IsRead is only used by notifications, which list unread ones first.
/// </summary>
public sealed record PageCursor(DateTime CreatedAt, Guid Id, bool IsRead = false)
{
    public override string ToString()
    {
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{CreatedAt.Ticks}|{Id:N}|{(IsRead ? 1 : 0)}")));
    }

    public static bool TryParse(string text, out PageCursor? cursor)
    {
        cursor = null;
        if (!Base64Url.IsValid(text))
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split('|');
        if (parts.Length != 3
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(parts[1], "N", out var id)
            || parts[2] is not ("0" or "1"))
        {
            return false;
        }

        cursor = new PageCursor(new DateTime(ticks, DateTimeKind.Utc), id, parts[2] == "1");
        return true;
    }
}

public sealed record PageRequest(int Limit, PageCursor? After)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    public static bool TryCreate(int? limit, string? cursor, out PageRequest page)
    {
        PageCursor? after = null;
        var valid = limit is null or (>= 1 and <= MaxLimit)
                    && (string.IsNullOrEmpty(cursor) || PageCursor.TryParse(cursor, out after));
        page = new PageRequest(limit ?? DefaultLimit, after);
        return valid;
    }
}
