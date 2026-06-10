using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillExistingLeaveRequestActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "ActivityLogs" ("Id", "ActorUserId", "Action", "Message", "CreatedAt", "LeaveRequestId")
                SELECT
                    (
                        substr(md5(lr."Id"::text || ':leave-requested'), 1, 8) || '-' ||
                        substr(md5(lr."Id"::text || ':leave-requested'), 9, 4) || '-' ||
                        substr(md5(lr."Id"::text || ':leave-requested'), 13, 4) || '-' ||
                        substr(md5(lr."Id"::text || ':leave-requested'), 17, 4) || '-' ||
                        substr(md5(lr."Id"::text || ':leave-requested'), 21, 12)
                    )::uuid,
                    lr."EmployeeId",
                    0,
                    'Employee submitted ' ||
                        CASE lr."LeaveType"
                            WHEN 0 THEN 'Annual'
                            WHEN 1 THEN 'Sick'
                            WHEN 2 THEN 'Personal'
                            ELSE 'Unknown'
                        END ||
                        ' leave from ' ||
                        to_char(lr."StartDate", 'YYYY-MM-DD') || ' to ' ||
                        to_char(lr."EndDate", 'YYYY-MM-DD') || '.',
                    lr."CreatedAt",
                    lr."Id"
                FROM "LeaveRequests" lr
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "ActivityLogs" al
                    WHERE al."LeaveRequestId" = lr."Id"
                      AND al."Action" = 0
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "ActivityLogs"
                WHERE "Action" = 0
                  AND "Message" LIKE 'Employee submitted %'
                  AND "LeaveRequestId" IS NOT NULL;
                """);
        }
    }
}
