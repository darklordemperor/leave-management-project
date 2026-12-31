# Indexes and Query Plans

[README](../../README.md#query-plans) · [Guide](../concepts.md#step-6-background-expiration-and-hr-oversight) · Database & Performance

## How do partial and composite indexes cut query times from seconds to milliseconds?

An API that feels instant with 20 test rows can crawl once a company accumulates 200,000 leave requests, notifications, and activity logs. Full table scans and sorts waste CPU, blow out memory, and hold row locks longer than necessary.

Every frequent query in this repository is backed by a matching **composite** or **partial** index in PostgreSQL, and verified with `scripts/query-plans/seed.sql` and `scripts/query-plans/explain.sql` against 200,000 synthetic rows.

```mermaid
flowchart LR
    Seed["scripts/query-plans/seed.sql\n(200,000 rows)"] --> Explain["scripts/query-plans/explain.sql\nEXPLAIN (ANALYZE, BUFFERS)"]
    Explain --> Plans["Inspect for Seq Scan, Sort, Buffers"]
    Plans --> Idx["Composite + Partial Indexes\n(LeaveModel, NotificationsModel, MessagingModel)"]
```

## How the project implements it

[LeaveModel.cs · L51–64](../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L51-L64)

```csharp
            // Lists of one employee, and of everyone
            entity.HasIndex(request => new { request.EmployeeId, request.CreatedAt, request.Id })
                .IsDescending(false, true, true);
            entity.HasIndex(request => new { request.CreatedAt, request.Id }).IsDescending();
            // Pending requests of a team, and the expiry job. Small, because most requests are decided
            entity.HasIndex(request => new { request.EmployeeId, request.ExpiresAt })
                .HasFilter($"""
                    "Status" = {(int)LeaveRequestStatus.Pending}
                    """);
            // Who is away: read while the team is locked, so it has to be quick. Leaves out the years before
            entity.HasIndex(request => new { request.EmployeeId, request.EndDate })
                .HasFilter($"""
                    "Status" IN ({(int)LeaveRequestStatus.Pending}, {(int)LeaveRequestStatus.Approved})
                    """);
```

Two partial indexes keep hot operational queries tiny even after years of history:
- `WHERE "Status" = 0` (`Pending`) indexes only undecided requests for the manager review queue and the hourly `LeaveRequestExpiryService`.
- `WHERE "Status" IN (0, 1)` (`Pending`, `Approved`) indexes only active away periods for `TeamRepository.ListAwayAsync` while `ManagerProfile` is locked.
- Similarly, `MessagingModel` defines `IX_OutboxEvents_Unpublished` (`WHERE "PublishedAt" IS NULL`) so the outbox publisher scans a nearly empty index.

[explain.sql · L25–33](../../scripts/query-plans/explain.sql#L25-L33)

```sql
\echo '=== A later page of all requests, for HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE ("CreatedAt", "Id") < (now() - interval '300 days', :'employee')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Employees with expired requests, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT DISTINCT "EmployeeId" FROM "LeaveRequests" WHERE "Status" = 0 AND "ExpiresAt" <= now()
ORDER BY "EmployeeId" LIMIT 100;
```

Measured benchmarks recorded in `README.md` (before vs. after migration `AddListIndexesAndFastRefreshTokens` on 200,000 rows):
- **Late HR page**: `23 ms` (full table scan) → **`0.1 ms`** (index seek)
- **Pending team requests**: `11 ms` → **`3.4 ms`**
- **Expired requests (hourly job)**: `10 ms` → **`0.1 ms`**
- **Refresh token lookup**: `7.5 s` (BCrypt loop, 60 users) → **`12 ms`** (SHA-256 unique index, 5,000 users)

## What happens when it fails?

- **Slow queries in Docker**: `docker-compose.yml` launches PostgreSQL with `log_min_duration_statement=500` and `log_lock_waits=on`, so any query exceeding 500 ms or lock wait exceeding 1 second is printed to `docker compose logs postgres`.
- **Missing index on new filters**: Adding a new `WHERE` or `ORDER BY` clause without checking `scripts/query-plans/` can silently regress a query back to a sequential scan.

## What to check

Run the throwaway 200,000-row query-plan check documented in [README.md](../../README.md#query-plans):

```bash
docker run -d --rm --name leave-plans -e POSTGRES_PASSWORD=plans -e POSTGRES_DB=plans -p 127.0.0.1:5455:5432 postgres:16-alpine
POSTGRES_PORT=5455 POSTGRES_DB=plans POSTGRES_USER=postgres POSTGRES_PASSWORD=plans dotnet ef database update --project backend/LeaveManagement.API
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/seed.sql
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/explain.sql
docker stop leave-plans
```

Expected result: Every `EXPLAIN (ANALYZE, BUFFERS)` plan uses index scans with low shared buffer reads instead of `Seq Scan` + `Sort`.

Related · [Cursor Pagination](cursor-pagination.md) · [Refresh Token Rotation](refresh-token-rotation.md)

---

Previous · [Cursor Pagination](cursor-pagination.md) · Next · [Transactional Outbox](transactional-outbox.md)
