-- Fake data for looking at query plans. Only for an empty throwaway database: see README.md, "Query plans".
-- 100 managers, 5,000 employees, and 200,000 leave requests, notifications, activity logs, and balance changes.
\set ON_ERROR_STOP on
SET search_path TO identity, leave, notifications;
SELECT count(*) > 1 AS has_users FROM "Users" \gset
\if :has_users
  \echo 'This database already has users. Nothing was added.'
  \quit
\endif

INSERT INTO "Users" ("Id", "Username", "PasswordHash", "Role", "CreatedAt")
SELECT md5('user' || n)::uuid, 'user' || n, 'nobody logs in with this', CASE WHEN n <= 100 THEN 1 ELSE 2 END,
       now() - n * interval '1 minute'
FROM generate_series(1, 5100) n;

INSERT INTO "EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "ManagerId", "JoinedAt")
SELECT md5('profile' || n)::uuid, md5('user' || n)::uuid, 'First' || n, 'Last' || n, 'Department ' || n % 20,
       md5('user' || 1 + n % 100)::uuid, now()
FROM generate_series(101, 5100) n;

INSERT INTO "EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "JoinedAt")
SELECT md5('profile' || n)::uuid, md5('user' || n)::uuid, 'First' || n, 'Last' || n, 'Management', now()
FROM generate_series(1, 100) n;

-- Status 0 (pending) for 2 of 100, and the others decided. 200 approved ones wait to be cancelled
INSERT INTO "LeaveRequests" ("Id", "EmployeeId", "LeaveType", "StartDate", "EndDate", "Days", "Reason", "Status",
                             "IdempotencyKey", "CreatedAt", "UpdatedAt", "ExpiresAt", "CancellationRequestedAt")
SELECT md5('request' || n)::uuid, md5('user' || 101 + n % 5000)::uuid,
       (ARRAY['Annual', 'Sick', 'Personal'])[1 + n % 3], date '2015-01-01' + n / 50,
       date '2015-01-01' + n / 50, 1, 'Reason ' || n, CASE WHEN n % 100 < 2 THEN 0 ELSE 1 + n % 4 END, 'key' || n,
       now() - n * interval '5 minutes', now(),
       now() - n * interval '5 minutes' + interval '690 days',
       CASE WHEN n % 1000 = 4 THEN now() END
FROM generate_series(1, 200000) n;

INSERT INTO "Notifications" ("Id", "UserId", "Message", "Type", "IsRead", "CreatedAt", "LeaveRequestId")
SELECT md5('notification' || n)::uuid, md5('user' || 101 + n % 5000)::uuid, 'Message ' || n, 0, n % 10 <> 0,
       now() - n * interval '5 minutes', md5('request' || n)::uuid
FROM generate_series(1, 200000) n;

INSERT INTO "ActivityLogs" ("Id", "ActorUserId", "Action", "Message", "CreatedAt", "LeaveRequestId")
SELECT md5('log' || n)::uuid, md5('user' || 101 + n % 5000)::uuid, 0, 'Message ' || n,
       now() - n * interval '5 minutes', md5('request' || n)::uuid
FROM generate_series(1, 200000) n;

INSERT INTO "LeaveBalanceChanges" ("Id", "EmployeeProfileId", "Year", "LeaveType", "Days", "DaysLeft", "Reason",
                                   "ActorUserId", "CreatedAt")
SELECT md5('change' || n)::uuid, md5('profile' || 101 + n % 5000)::uuid, 2027, 'Annual', -1, 5, 3,
       md5('user' || 101 + n % 5000)::uuid, now() - n * interval '5 minutes'
FROM generate_series(1, 200000) n;

-- A file for every tenth request, 3 devices for everybody, and some who leave or still have days of last year
INSERT INTO "LeaveAttachments" ("Id", "LeaveRequestId", "UploadedByUserId", "FileName", "ContentType", "SizeBytes",
                                "StorageKey", "CreatedAt")
SELECT md5('file' || n)::uuid, md5('request' || n)::uuid, md5('user' || 101 + n % 5000)::uuid,
       'note.pdf', 'application/pdf', 1000, 'note' || n, now()
FROM generate_series(10, 200000, 10) n;

-- Long leave that the manager approved already, and that waits for HR
UPDATE "LeaveRequests" SET "ManagerApprovedAt" = now()
WHERE "Id" IN (SELECT md5('request' || n)::uuid FROM generate_series(1000, 200000, 1000) n);

INSERT INTO "LeaveComments" ("Id", "LeaveRequestId", "AuthorUserId", "Text", "CreatedAt")
SELECT md5('comment' || n)::uuid, md5('request' || 1 + n % 50000)::uuid, md5('user' || 101 + n % 5000)::uuid,
       'Comment ' || n, now() - n * interval '5 minutes'
FROM generate_series(1, 200000) n;

-- Status 0 (pending) for 2 of 100, and the others approved
INSERT INTO "OvertimeRequests" ("Id", "EmployeeId", "WorkedOn", "Days", "Reason", "Status", "CreatedAt", "UpdatedAt")
SELECT md5('overtime' || n)::uuid, md5('user' || 101 + n % 5000)::uuid, date '2020-01-01' + n / 5000, 1, 'Reason ' || n,
       CASE WHEN n % 100 < 2 THEN 0 ELSE 1 END, now() - n * interval '5 minutes', now()
FROM generate_series(1, 100000) n;

INSERT INTO "RefreshTokens" ("Id", "UserId", "FamilyId", "TokenHash", "CreatedAt", "ExpiresAt", "IsRevoked",
                             "SessionStartedAt")
SELECT md5('token' || n)::uuid, md5('user' || 1 + n % 5100)::uuid, md5('family' || n % 15300)::uuid, 'hash' || n,
       now() - n * interval '1 second', now() + interval '7 days', n > 15300, now()
FROM generate_series(1, 200000) n;

UPDATE "EmployeeProfiles"
SET "CarriedOverDaysLeft" = 2, "BalanceYear" = 2027
WHERE "UserId" IN (SELECT md5('user' || n)::uuid FROM generate_series(101, 1100) n);
UPDATE "EmployeeProfiles" SET "LastWorkingDay" = current_date - 1
WHERE "UserId" IN (SELECT md5('user' || n)::uuid FROM generate_series(201, 210) n);

-- 10 webhooks with 20,000 messages each, of which 50 wait and 950 were given up
INSERT INTO "Webhooks" ("Id", "Name", "Url", "EncryptedSecret", "CreatedAt")
SELECT md5('webhook' || n)::uuid, 'System ' || n, 'https://system' || n || '.example.com/', 'secret', now()
FROM generate_series(0, 9) n;
INSERT INTO "WebhookDeliveries" ("Id", "WebhookId", "EventId", "Type", "Body", "Attempts", "NextAttemptAt", "DeliveredAt",
                                 "LastError", "CreatedAt")
SELECT md5('delivery' || n)::uuid, md5('webhook' || n % 10)::uuid, md5('event' || n)::uuid, 'leave.approved',
       repeat('x', 400), 1, CASE WHEN n % 4000 < 10 THEN now() - n * interval '1 second' END,
       CASE WHEN n % 200 >= 10 THEN now() END, CASE WHEN n % 200 < 10 THEN 'The other system cannot be reached' END,
       now() - n * interval '10 seconds'
FROM generate_series(1, 200000) n;

INSERT INTO "DeadLetters" ("Id", "Payload", "Error", "FailedAt")
SELECT md5('letter' || n)::uuid, repeat('x', 400), 'Something broke', now() - n * interval '1 minute'
FROM generate_series(1, 20000) n;

INSERT INTO "ActivityArchives" ("Id", "Month", "Entries", "StorageKey", "CreatedAt")
SELECT md5('archive' || n)::uuid, date '2010-01-01' + n * interval '1 month', 1000, 'archive' || n, now()
FROM generate_series(1, 120) n;

-- A mail server that has been away for a while, and two browsers for everybody
INSERT INTO "OutgoingMessages" ("Id", "Channel", "EncryptedContent", "Attempts", "NextAttemptAt", "ExpiresAt", "CreatedAt")
SELECT md5('message' || n)::uuid, n % 2, repeat('x', 4000), n % 5, now() + (n - 2000) * interval '1 second',
       now() + interval '2 days', now() - n * interval '1 second'
FROM generate_series(1, 20000) n;
INSERT INTO "PushSubscriptions" ("Id", "UserId", "Endpoint", "P256dh", "Auth", "Language", "CreatedAt")
SELECT md5('browser' || n)::uuid, md5('user' || 1 + n % 5100)::uuid, 'https://push.example.com/' || n, 'key', 'auth', 'en', now()
FROM generate_series(1, 10200) n;
INSERT INTO "NotificationPreferences" ("UserId", "EmailEnabled", "EmailAddress", "EmailConfirmedAt", "Language", "SummaryEmail",
                                       "LastSummaryOn", "UpdatedAt")
SELECT md5('user' || n)::uuid, true, 'user' || n || '@example.com', now(), 'en', CASE WHEN n <= 100 THEN 1 + n % 2 ELSE 0 END,
       CASE WHEN n <= 100 THEN current_date - n % 3 END, now()
FROM generate_series(1, 5100) n;
INSERT INTO "ManagerDelegations" ("Id", "ManagerId", "DelegateManagerId", "StartDate", "EndDate", "CreatedAt")
SELECT md5('delegation' || n)::uuid, md5('user' || n)::uuid, md5('user' || n + 1)::uuid, current_date - 1, current_date + 1, now()
FROM generate_series(1, 99) n;

INSERT INTO "LeaveDrafts" ("Id", "EmployeeId", "HalfDay", "Reason", "UpdatedAt")
SELECT md5('draft' || n)::uuid, md5('user' || 101 + n % 5000)::uuid, 0, 'Draft ' || n, now()
FROM generate_series(1, 20000) n;
INSERT INTO "ApiKeys" ("Id", "Name", "KeyHash", "Start", "CreatedAt")
SELECT md5('key' || n)::uuid, 'System ' || n, 'hash' || n, 'leave_' || n, now() FROM generate_series(1, 20) n;
INSERT INTO "PasswordResetRequests" ("Id", "Username", "CreatedAt")
SELECT md5('reset' || n)::uuid, 'user' || n, now() FROM generate_series(1, 1000) n;
-- Requests change at different times
UPDATE "LeaveRequests" SET "UpdatedAt" = "CreatedAt" + interval '1 day';

ANALYZE;
