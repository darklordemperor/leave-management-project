using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveYears : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DaysByYear",
                schema: "leave",
                table: "LeaveRequests",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<Guid>(
                name: "RecordedByUserId",
                schema: "leave",
                table: "LeaveRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ProrateFirstYear",
                schema: "leave",
                table: "LeavePolicies",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "BalanceYear",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LastYear",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TakenAhead",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "LeaveBalanceChanges",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LeaveType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Days = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    DaysLeft = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    Reason = table.Column<int>(type: "integer", nullable: false),
                    LeaveRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveBalanceChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveBalanceChanges_EmployeeProfiles_EmployeeProfileId",
                        column: x => x.EmployeeProfileId,
                        principalSchema: "leave",
                        principalTable: "EmployeeProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                schema: "leave",
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 1,
                column: "ProrateFirstYear",
                value: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceChanges_EmployeeProfileId_CreatedAt_Id",
                schema: "leave",
                table: "LeaveBalanceChanges",
                columns: new[] { "EmployeeProfileId", "CreatedAt", "Id" },
                descending: new[] { false, true, true });

            // By hand. Balances are those of the last rollover, or of the year somebody joined when there was none since
            migrationBuilder.Sql("""
                UPDATE leave."EmployeeProfiles"
                SET "BalanceYear" = GREATEST(
                    EXTRACT(YEAR FROM "JoinedAt" AT TIME ZONE 'UTC')::int,
                    (SELECT MAX("Year") FROM leave."YearlyRollovers"));
                """);

            // The balance as it is now paid for these requests, so it is where their days go back to
            migrationBuilder.Sql("""
                UPDATE leave."LeaveRequests" request
                SET "DaysByYear" = jsonb_build_object(profile."BalanceYear"::text, request."Days")
                FROM leave."EmployeeProfiles" profile
                WHERE profile."UserId" = request."EmployeeId" AND request."Days" > 0;
                """);

            // Managers take leave too from now on, and get the days of this year
            migrationBuilder.Sql("""
                INSERT INTO leave."EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "BalanceYear",
                    "AnnualLeaveBalance", "SickLeaveBalance", "OtherLeaveBalances", "JoinedAt")
                SELECT gen_random_uuid(), manager."UserId", manager."FirstName", manager."LastName", manager."Department",
                    GREATEST(EXTRACT(YEAR FROM now() AT TIME ZONE 'UTC')::int,
                        (SELECT MAX("Year") FROM leave."YearlyRollovers")),
                    policy."DefaultAnnualDays", policy."DefaultSickDays",
                    COALESCE((SELECT jsonb_object_agg("Name", "DefaultDays") FROM leave."LeaveTypes"
                              WHERE "DefaultDays" IS NOT NULL), '{}'),
                    now()
                FROM leave."ManagerProfiles" manager CROSS JOIN leave."LeavePolicies" policy
                WHERE NOT EXISTS (SELECT 1 FROM leave."EmployeeProfiles" profile WHERE profile."UserId" = manager."UserId");
                """);

            // The first line of every history (Opening = 0)
            migrationBuilder.Sql("""
                INSERT INTO leave."LeaveBalanceChanges" ("Id", "EmployeeProfileId", "Year", "LeaveType", "Days", "DaysLeft",
                    "Reason", "ActorUserId", "CreatedAt")
                SELECT gen_random_uuid(), profile."Id", profile."BalanceYear", balance.type, balance.days, balance.days,
                    0, profile."UserId", now()
                FROM leave."EmployeeProfiles" profile
                CROSS JOIN LATERAL (
                    VALUES ('Annual', profile."AnnualLeaveBalance"), ('Sick', profile."SickLeaveBalance")
                    UNION ALL
                    SELECT key, value::numeric FROM jsonb_each_text(profile."OtherLeaveBalances")
                ) AS balance (type, days)
                WHERE balance.days <> 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The version before knows no leave of managers. Their requests stay, but nobody sees them
            migrationBuilder.Sql("""
                DELETE FROM leave."EmployeeProfiles" profile USING leave."ManagerProfiles" manager
                WHERE manager."UserId" = profile."UserId";
                """);

            migrationBuilder.DropTable(
                name: "LeaveBalanceChanges",
                schema: "leave");

            migrationBuilder.DropColumn(
                name: "DaysByYear",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "RecordedByUserId",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "ProrateFirstYear",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "BalanceYear",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "LastYear",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "TakenAhead",
                schema: "leave",
                table: "EmployeeProfiles");
        }
    }
}
