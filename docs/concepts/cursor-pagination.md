# Cursor Pagination

[README](../../README.md#api-endpoints) · [Guide](../concepts.md#step-6-background-expiration-and-hr-oversight) · Database & Performance

## How does Base64Url keyset pagination keep late pages fast and prevent shifting rows?

Traditional `OFFSET 50000 LIMIT 20` pagination forces PostgreSQL to read and discard 50,000 rows before returning 20. Worse, if a new leave request arrives while HRAdmin is reading page 1, clicking page 2 shifts every row down by one and duplicates the last item from page 1.

All growing lists in this system (`/api/leave-requests`, `/api/notifications`, `/api/admin/activity-logs`) use **keyset (cursor) pagination**. Every list returns `Page<T> { items, nextCursor }` (default `limit = 20`, max `100`). The cursor encodes the last row's sort key (`CreatedAt.Ticks | Id | IsRead`) in Base64Url. PostgreSQL jumps straight to that position via a composite B-tree index using row-value comparison (`("CreatedAt", "Id") < (after.CreatedAt, after.Id)`).

```mermaid
flowchart LR
    Req["GET /api/leave-requests?limit=20&cursor=..."] --> Parse["PageRequest.TryCreate\nDecode Base64Url PageCursor"]
    Parse --> Query["WHERE (CreatedAt, Id) < (after.CreatedAt, after.Id)\nORDER BY CreatedAt DESC, Id DESC\nLIMIT 21"]
    Query --> Check{"Returned 21 rows?"}
    Check -->|Yes| More["Return first 20 +\nnextCursor = encode(row[19])"]
    Check -->|No| End["Return all rows +\nnextCursor = null"]
```

## How the project implements it

[Page.cs · L13–57](../../backend/Modules/LeaveManagement.Shared/Api/Page.cs#L13-L57)

```csharp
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
```

Fetching `limit + 1` rows eliminates a separate `COUNT(*)` query just to know whether another page exists. Including `Id` as a tiebreaker guarantees deterministic ordering even when two rows share the exact same `CreatedAt` timestamp.

[LeaveRequestRepository.cs · L157–168](../../backend/Modules/LeaveManagement.Leave/LeaveRequestRepository.cs#L157-L168)

```csharp
        if (page.After is { } after)
        {
            query = query.Where(request => EF.Functions.LessThan(
                ValueTuple.Create(request.CreatedAt, request.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
```

EF Core translates `EF.Functions.LessThan(ValueTuple.Create(...), ...)` directly to PostgreSQL's native row-value comparison `("CreatedAt", "Id") < (@p0, @p1)`, which uses the descending composite index `("CreatedAt" DESC, "Id" DESC)` for an O(log N) index seek. Notifications extend this pattern by sorting `IsRead ASC, CreatedAt DESC, Id DESC` so unread notifications always appear first.

## What happens when it fails?

- **Malformed cursor or out-of-range limit**: `PageRequest.TryCreate` returns `false`, and endpoints respond with `400 Bad Request` (`ApiResults.InvalidPage()`).
- **Double-clicking "Load more" in the UI**: `LeaveRequestStore.loadMore()` checks `if (this.nextCursor() === cursor)` after the HTTP call resolves so duplicate clicks cannot append the same page twice.
- **Trade-off**: Cursor pagination does not support jumping directly to arbitrary page numbers (e.g. "Page 7").

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~PagingTests"
```

Expected result: Tests confirm cursor round-tripping, invalid cursor/limit rejection, and stable paging across concurrent inserts.

Related · [Indexes and Query Plans](indexes-and-query-plans.md) · [Angular Signals Stores](angular-signals-stores.md)

---

Previous · [Schema Ownership and Migrations](schema-ownership-and-migrations.md) · Next · [Indexes and Query Plans](indexes-and-query-plans.md)
