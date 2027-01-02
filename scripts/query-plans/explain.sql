-- The plans of the queries that run most often, against the data of seed.sql. Look for "Seq Scan", "Sort", and
-- "Buffers": every buffer is a page of 8 kB that had to be read.
\pset tuples_only on
\pset footer off
SET search_path TO identity, leave, notifications;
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

\echo '=== Approved leave of a team that waits to be cancelled'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" r
WHERE "Status" = 1 AND "CancellationRequestedAt" IS NOT NULL AND EXISTS (
    SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" = :'manager')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Who of a team is away in a period, while the team is locked'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "StartDate", "EndDate" FROM "LeaveRequests" r
WHERE "Status" IN (0, 1) AND "LeaveType" <> 'Sick' AND NOT EXISTS (
        SELECT 1 FROM "LeaveTypes" t WHERE NOT t."CountsForTeamLimit" AND t."Name" = r."LeaveType")
    AND "StartDate" <= current_date + 5 AND "EndDate" >= current_date
    AND EXISTS (SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" = :'manager');

\echo '=== A later page of all requests, for HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE ("CreatedAt", "Id") < (now() - interval '300 days', :'employee')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== A later part of the CSV export of requests'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE "EndDate" >= date '2015-01-01'
    AND ("CreatedAt", "Id") < (now() - interval '300 days', :'employee')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 1000;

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
SELECT * FROM "ActivityLogs" ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== The balance history of an employee'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveBalanceChanges" WHERE "EmployeeProfileId" = md5('profile101')::uuid
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Pending requests HR decides about, because nobody else can'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" r
WHERE "Status" = 0 AND EXISTS (
    SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" IS NULL)
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Whether a session is still there, for every request'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT EXISTS (SELECT 1 FROM "RefreshTokens" WHERE "FamilyId" = md5('family150')::uuid AND NOT "IsRevoked");

\echo '=== The devices of a user'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "RefreshTokens" WHERE "UserId" = :'employee' AND NOT "IsRevoked" AND "ExpiresAt" > now()
ORDER BY "CreatedAt" DESC;

\echo '=== Whose last working day is over, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "UserId" FROM "EmployeeProfiles"
WHERE "LastWorkingDay" IS NOT NULL AND NOT "IsAccountClosed" AND "LastWorkingDay" < current_date
ORDER BY "LastWorkingDay";

\echo '=== Who still has days of last year, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "UserId" FROM "EmployeeProfiles"
WHERE "CarriedOverDaysLeft" > 0 AND "BalanceYear" BETWEEN 2026 AND 2027 ORDER BY "UserId" LIMIT 100;

\echo '=== Old files to delete, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveAttachments" a
WHERE EXISTS (
    SELECT 1 FROM "LeaveRequests" r WHERE r."EndDate" < date '2016-01-01' AND r."Status" <> 0 AND r."Id" = a."LeaveRequestId")
ORDER BY "Id" LIMIT 100;

\echo '=== One page of the long leave that waits for HR after the manager'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" r
WHERE "Status" = 0 AND ("ManagerApprovedAt" IS NOT NULL OR EXISTS (
    SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" IS NULL))
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== The comments of a request'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveComments" WHERE "LeaveRequestId" = md5('request150')::uuid
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== How many comments each request of a page has'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "LeaveRequestId", count(*) FROM "LeaveComments"
WHERE "LeaveRequestId" = ANY (ARRAY(SELECT md5('request' || n)::uuid FROM generate_series(1, 20) n))
GROUP BY "LeaveRequestId";

\echo '=== The overtime requests of an employee'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "OvertimeRequests" WHERE "EmployeeId" = :'employee' ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== The overtime that waits for a manager'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "OvertimeRequests" r
WHERE "Status" = 0 AND EXISTS (
    SELECT 1 FROM "EmployeeProfiles" p WHERE p."UserId" = r."EmployeeId" AND p."ManagerId" = :'manager')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Whose time off for overtime expires, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "UserId" FROM "EmployeeProfiles"
WHERE "CompensatoryExpiresOn" IS NOT NULL AND "CompensatoryExpiresOn" < current_date ORDER BY "UserId" LIMIT 100;

\echo '=== Messages to other systems that are due, every few seconds'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "Id" FROM "WebhookDeliveries" WHERE "NextAttemptAt" <= now() ORDER BY "NextAttemptAt" LIMIT 10 FOR UPDATE SKIP LOCKED;

\echo '=== The webhooks with what happened to their messages, for HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT w.*,
    (SELECT max(d."DeliveredAt") FROM "WebhookDeliveries" d WHERE d."WebhookId" = w."Id"),
    (SELECT count(*) FROM "WebhookDeliveries" d WHERE d."WebhookId" = w."Id" AND d."DeliveredAt" IS NULL AND d."NextAttemptAt" IS NOT NULL),
    (SELECT count(*) FROM "WebhookDeliveries" d
     WHERE d."WebhookId" = w."Id" AND d."DeliveredAt" IS NULL AND d."NextAttemptAt" IS NULL),
    (SELECT d."LastError" FROM "WebhookDeliveries" d
     WHERE d."WebhookId" = w."Id" AND d."DeliveredAt" IS NULL AND d."LastError" IS NOT NULL
     ORDER BY d."CreatedAt" DESC LIMIT 1)
FROM "Webhooks" w ORDER BY w."Name", w."Id";

\echo '=== A later page of the events that failed'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "DeadLetters" WHERE ("FailedAt", "Id") < (now() - interval '5 days', :'employee')
ORDER BY "FailedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== The oldest activity, for the job that moves it into files'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "CreatedAt" FROM "ActivityLogs" WHERE "CreatedAt" < now() - interval '600 days' ORDER BY "CreatedAt" LIMIT 1;

\echo '=== The activity of a month, for its file'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "ActivityLogs" WHERE "CreatedAt" >= now() - interval '630 days' AND "CreatedAt" < now() - interval '600 days'
ORDER BY "CreatedAt", "Id";

\echo '=== Emails and push messages that are due, every few seconds'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "Id" FROM "OutgoingMessages" WHERE "NextAttemptAt" <= now() ORDER BY "NextAttemptAt" LIMIT 10 FOR UPDATE SKIP LOCKED;

\echo '=== The oldest email that did not arrive at once, for the alert'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT min("CreatedAt") FROM "OutgoingMessages" WHERE "Channel" = 0 AND "Attempts" > 0;

\echo '=== The browsers of a user that get push messages'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "PushSubscriptions" WHERE "UserId" = :'employee';

\echo '=== Whose summary email is due'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT "UserId" FROM "NotificationPreferences"
WHERE "EmailConfirmedAt" IS NOT NULL AND (("SummaryEmail" = 1 AND "LastSummaryOn" < current_date)
    OR ("SummaryEmail" = 2 AND "LastSummaryOn" < current_date - 2));

\echo '=== What waits for a manager and a stand-in, for the summary email'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT p."FirstName", p."LastName", r."StartDate", r."EndDate"
FROM "LeaveRequests" r JOIN "EmployeeProfiles" p ON r."EmployeeId" = p."UserId"
WHERE r."Status" = 0 AND r."ManagerApprovedAt" IS NULL AND p."ManagerId" IS NOT NULL AND (p."ManagerId" = :'manager' OR EXISTS (
        SELECT 1 FROM "ManagerDelegations" d WHERE d."ManagerId" = p."ManagerId" AND d."DelegateManagerId" = :'manager'
            AND d."StartDate" <= current_date AND d."EndDate" >= current_date))
ORDER BY r."CreatedAt", r."Id" LIMIT 20;

\echo '=== Who of a team is away this week, for the summary email'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT p."FirstName", p."LastName", r."StartDate", r."EndDate"
FROM "LeaveRequests" r JOIN "EmployeeProfiles" p ON r."EmployeeId" = p."UserId"
WHERE r."Status" = 1 AND r."StartDate" <= current_date + 6 AND r."EndDate" >= current_date AND p."ManagerId" IS NOT NULL AND (p."ManagerId" = :'manager' OR EXISTS (
        SELECT 1 FROM "ManagerDelegations" d WHERE d."ManagerId" = p."ManagerId" AND d."DelegateManagerId" = :'manager'
            AND d."StartDate" <= current_date AND d."EndDate" >= current_date))
ORDER BY r."StartDate", p."FirstName", p."LastName" LIMIT 20;

\echo '=== Everybody who is away this week, for the summary email of HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT p."FirstName", p."LastName", r."StartDate", r."EndDate"
FROM "LeaveRequests" r JOIN "EmployeeProfiles" p ON r."EmployeeId" = p."UserId"
WHERE r."Status" = 1 AND r."StartDate" <= current_date + 6 AND r."EndDate" >= current_date
ORDER BY r."StartDate", p."FirstName", p."LastName" LIMIT 20;

\echo '=== A later page of the approved leave that changed, for payroll'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE "Status" IN (1, 3) AND "UpdatedAt" >= now() - interval '300 days'
    AND ("UpdatedAt", "Id") > (now() - interval '200 days', :'employee')
ORDER BY "UpdatedAt", "Id" LIMIT 101;

\echo '=== The approved leave of a month, for payroll'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE "Status" IN (1, 3) AND "EndDate" >= current_date - 30 AND "StartDate" <= current_date
ORDER BY "UpdatedAt", "Id" LIMIT 101;

\echo '=== The drafts of an employee'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveDrafts" WHERE "EmployeeId" = :'employee' ORDER BY "UpdatedAt" DESC;

\echo '=== The next request for a new password, every few seconds'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "PasswordResetRequests" ORDER BY "CreatedAt" LIMIT 1 FOR UPDATE SKIP LOCKED;
