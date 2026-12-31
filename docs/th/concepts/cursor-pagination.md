# การแบ่งหน้าด้วย Cursor Pagination (Cursor Pagination)

[README](../../../README.th.md#รายการ-api-endpoints) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-6-การหมดอายุอัตโนมัติและการตรวจสอบของ-hr) · ฐานข้อมูลและประสิทธิภาพ

## Base64Url Keyset Pagination ช่วยให้หน้าท้าย ๆ เร็วเท่าหน้าแรกและไม่เกิดแถวซ้ำเมื่อมีข้อมูลใหม่ได้อย่างไร?

การแบ่งหน้าแบบเดิม (`OFFSET 50000 LIMIT 20`) บังคับให้ PostgreSQL ต้องอ่านแล้วทิ้งข้อมูล 50,000 แถวก่อนส่งคืน 20 แถว และหากมีใบลาใหม่เข้ามาขณะ HRAdmin ดูหน้า 1 พอคลิกหน้า 2 แถวสุดท้ายของหน้า 1 จะเลื่อนมาซ้ำที่หน้า 2

รายการที่เติบโตได้ทั้งหมดในระบบ (`/api/leave-requests`, `/api/notifications`, `/api/admin/activity-logs`) จึงใช้ **Keyset (Cursor) Pagination** คืนค่า `Page<T> { items, nextCursor }` (ค่าเริ่มต้น `limit = 20`, สูงสุด `100`) โดย Cursor เข้ารหัสคีย์เรียงลำดับของแถวสุดท้าย (`CreatedAt.Ticks | Id | IsRead`) เป็น Base64Url เพื่อให้ PostgreSQL กระโดดไปยังตำแหน่งนั้นทันทีด้วย Composite B-Tree Index (`("CreatedAt", "Id") < (after.CreatedAt, after.Id)`)

```mermaid
flowchart LR
    Req["GET /api/leave-requests?limit=20&cursor=..."] --> Parse["PageRequest.TryCreate\nถอดรหัส Base64Url PageCursor"]
    Parse --> Query["WHERE (CreatedAt, Id) < (after.CreatedAt, after.Id)\nORDER BY CreatedAt DESC, Id DESC\nLIMIT 21"]
    Query --> Check{"ได้กลับมา 21 แถว?"}
    Check -->|ใช่| More["ส่งคืน 20 แถวแรก +\nnextCursor = encode(row[19])"]
    Check -->|ไม่ใช่| End["ส่งคืนทั้งหมด +\nnextCursor = null"]
```

## การทำงานในโปรเจกต์นี้

[Page.cs · L13–57](../../../backend/Modules/LeaveManagement.Shared/Api/Page.cs#L13-L57)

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

การดึงเผื่อ 1 แถว (`limit + 1`) ทำให้รู้ว่ามีหน้าถัดไปหรือไม่โดยไม่ต้องยิงคิวรี `COUNT(*)` แยก และการใส่ `Id` เป็นตัวตัดสินเมื่อ `CreatedAt` เท่ากันช่วยให้ลำดับแถวคงที่เสมอ

[LeaveRequestRepository.cs · L157–168](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestRepository.cs#L157-L168)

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

EF Core แปลง `EF.Functions.LessThan(ValueTuple.Create(...), ...)` เป็น Row-Value Comparison ของ PostgreSQL (`("CreatedAt", "Id") < (@p0, @p1)`) ซึ่งใช้ดัชนี `("CreatedAt" DESC, "Id" DESC)` แบบ O(log N) ส่วนการแจ้งเตือนขยายแนวคิดนี้ด้วยการเรียง `IsRead ASC, CreatedAt DESC, Id DESC` เพื่อให้รายการที่ยังไม่อ่านอยู่บนสุดเสมอ

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **Cursor ผิดรูปแบบหรือ `limit` นอกช่วง**: `PageRequest.TryCreate` คืน `false` และ Endpoint ตอบกลับ `400 Bad Request` (`ApiResults.InvalidPage()`)
- **กดปุ่ม "Load more" ซ้ำใน UI**: `LeaveRequestStore.loadMore()` ตรวจ `if (this.nextCursor() === cursor)` หลังคำขอจบเพื่อไม่ให้ต่อหน้าซ้ำ
- **ข้อแลกเปลี่ยน**: Cursor Pagination ไม่รองรับการกระโดดข้ามไปยังเลขหน้าแบบสุ่ม (เช่น ข้ามไปหน้า 7 ทันที)

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~PagingTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันการเข้ารหัส/ถอดรหัส Cursor, การปฏิเสธพารามิเตอร์ไม่ถูกต้อง และความเสถียรของรายการเมื่อมีข้อมูลแทรกเข้ามา

หัวข้อที่เกี่ยวข้อง · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md) · [Angular Signals Stores](angular-signals-stores.md)

---

ก่อนหน้า · [ความเป็นเจ้าของ Schema และ Migrations](schema-ownership-and-migrations.md) · ถัดไป · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md)
