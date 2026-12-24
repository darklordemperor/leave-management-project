-- The plans of the queries that run most often, against the data of seed.sql. Look for "Seq Scan", "Sort", and
-- "Buffers": every buffer is a page of 8 kB that had to be read.
\pset tuples_only on
\pset footer off
SELECT md5('user150')::uuid AS employee, md5('user2')::uuid AS manager \gset

\echo '=== One page of the requests of an employee'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE "EmployeeId" = :'employee' ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== One page of the pending requests of a team'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" r
WHERE "Status" = 0 AND EXISTS (
    SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" = :'manager')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== A later page of all requests, for HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE ("CreatedAt", "Id") < (now() - interval '300 days', :'employee')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Employees with expired requests, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT DISTINCT "EmployeeId" FROM "LeaveRequests" WHERE "Status" = 0 AND "ExpiresAt" <= now()
ORDER BY "EmployeeId" LIMIT 100;

\echo '=== The first notifications of a user, unread ones first'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "Notifications" WHERE "UserId" = :'employee'
ORDER BY "IsRead", "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== The newest activity'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT l.*, u."Username" FROM "ActivityLogs" l JOIN "Users" u ON u."Id" = l."ActorUserId"
ORDER BY l."CreatedAt" DESC, l."Id" DESC LIMIT 21;
