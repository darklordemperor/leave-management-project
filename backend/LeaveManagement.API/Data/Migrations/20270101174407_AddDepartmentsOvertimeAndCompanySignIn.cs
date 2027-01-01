using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentsOvertimeAndCompanySignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompensatoryDays",
                schema: "leave",
                table: "LeaveRequests",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<DateTime>(
                name: "ManagerApprovedAt",
                schema: "leave",
                table: "LeaveRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CompensatoryDaysValidFor",
                schema: "leave",
                table: "LeavePolicies",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<bool>(
                name: "ScaleByWorkingDays",
                schema: "leave",
                table: "LeavePolicies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SecondApprovalDays",
                schema: "leave",
                table: "LeavePolicies",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ServiceSteps",
                schema: "leave",
                table: "LeavePolicies",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.AddColumn<string>(
                name: "CompensatoryDays",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.AddColumn<DateOnly>(
                name: "CompensatoryExpiresOn",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EmployedSince",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BlockedPeriods",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Reason = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlockedPeriods", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CompanyAccounts",
                schema: "identity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Issuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    LinkedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyAccounts", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_CompanyAccounts_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Departments",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeaveComments",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveComments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveComments_LeaveRequests_LeaveRequestId",
                        column: x => x.LeaveRequestId,
                        principalSchema: "leave",
                        principalTable: "LeaveRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OvertimeRequests",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Days = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OvertimeRequests", x => x.Id);
                });

            migrationBuilder.UpdateData(
                schema: "leave",
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "CompensatoryDaysValidFor", "ScaleByWorkingDays", "SecondApprovalDays", "ServiceSteps" },
                values: new object[] { 90, false, 0m, "[]" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_ManagerApprovedAt",
                schema: "leave",
                table: "LeaveRequests",
                column: "ManagerApprovedAt",
                filter: "\"Status\" = 0 AND \"ManagerApprovedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeProfiles_CompensatoryExpiresOn",
                schema: "leave",
                table: "EmployeeProfiles",
                column: "CompensatoryExpiresOn",
                filter: "\"CompensatoryExpiresOn\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BlockedPeriods_EndDate",
                schema: "leave",
                table: "BlockedPeriods",
                column: "EndDate");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyAccounts_Issuer_Subject",
                schema: "identity",
                table: "CompanyAccounts",
                columns: new[] { "Issuer", "Subject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_NameKey",
                schema: "leave",
                table: "Departments",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveComments_AuthorUserId",
                schema: "leave",
                table: "LeaveComments",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveComments_LeaveRequestId_CreatedAt_Id",
                schema: "leave",
                table: "LeaveComments",
                columns: new[] { "LeaveRequestId", "CreatedAt", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_CreatedAt_Id",
                schema: "leave",
                table: "OvertimeRequests",
                columns: new[] { "CreatedAt", "Id" },
                descending: new bool[0],
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_EmployeeId_CreatedAt_Id",
                schema: "leave",
                table: "OvertimeRequests",
                columns: new[] { "EmployeeId", "CreatedAt", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_EmployeeId_WorkedOn",
                schema: "leave",
                table: "OvertimeRequests",
                columns: new[] { "EmployeeId", "WorkedOn" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");

            // The names that people wrote themselves become the list. Of several spellings the most frequent one wins
            migrationBuilder.Sql("""
                INSERT INTO leave."Departments" ("Id", "Name", "NameKey", "CreatedAt")
                SELECT gen_random_uuid(), "Name", lower("Name"), now()
                FROM (
                    SELECT DISTINCT ON (lower("Name")) "Name"
                    FROM (
                        SELECT btrim(regexp_replace("Department", '\s+', ' ', 'g')) AS "Name" FROM leave."EmployeeProfiles"
                        UNION ALL
                        SELECT btrim(regexp_replace("Department", '\s+', ' ', 'g')) FROM leave."ManagerProfiles"
                    ) used
                    WHERE "Name" <> ''
                    GROUP BY "Name"
                    ORDER BY lower("Name"), count(*) DESC, "Name"
                ) names;

                UPDATE leave."EmployeeProfiles" profile SET "Department" = department."Name"
                FROM leave."Departments" department
                WHERE lower(btrim(regexp_replace(profile."Department", '\s+', ' ', 'g'))) = department."NameKey"
                  AND profile."Department" <> department."Name";

                UPDATE leave."ManagerProfiles" profile SET "Department" = department."Name"
                FROM leave."Departments" department
                WHERE lower(btrim(regexp_replace(profile."Department", '\s+', ' ', 'g'))) = department."NameKey"
                  AND profile."Department" <> department."Name";
                """);

            // Compensatory is a built-in type from now on, so one that HR added gets another name
            migrationBuilder.Sql("""
                UPDATE leave."LeaveRequests" SET "LeaveType" = 'Compensatory leave' WHERE lower("LeaveType") = 'compensatory';
                UPDATE leave."LeaveBalanceChanges" SET "LeaveType" = 'Compensatory leave' WHERE lower("LeaveType") = 'compensatory';
                UPDATE leave."EmployeeProfiles" profile
                SET "OtherLeaveBalances" = (
                    SELECT jsonb_object_agg(CASE WHEN lower(key) = 'compensatory' THEN 'Compensatory leave' ELSE key END, value)
                    FROM jsonb_each(profile."OtherLeaveBalances"))
                WHERE EXISTS (
                    SELECT 1 FROM jsonb_object_keys(profile."OtherLeaveBalances") key WHERE lower(key) = 'compensatory');
                UPDATE leave."LeaveTypes" SET "Name" = 'Compensatory leave' WHERE lower("Name") = 'compensatory';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BlockedPeriods",
                schema: "leave");

            migrationBuilder.DropTable(
                name: "CompanyAccounts",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "Departments",
                schema: "leave");

            migrationBuilder.DropTable(
                name: "LeaveComments",
                schema: "leave");

            migrationBuilder.DropTable(
                name: "OvertimeRequests",
                schema: "leave");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_ManagerApprovedAt",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeProfiles_CompensatoryExpiresOn",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "CompensatoryDays",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "ManagerApprovedAt",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "CompensatoryDaysValidFor",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "ScaleByWorkingDays",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "SecondApprovalDays",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "ServiceSteps",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "CompensatoryDays",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "CompensatoryExpiresOn",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "EmployedSince",
                schema: "leave",
                table: "EmployeeProfiles");
        }
    }
}
