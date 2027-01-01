using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeparturesSessionsAndRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IpAddress",
                schema: "identity",
                table: "RefreshTokens",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SessionStartedAt",
                schema: "identity",
                table: "RefreshTokens",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                schema: "identity",
                table: "RefreshTokens",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CarriedOver",
                schema: "leave",
                table: "LeaveRequests",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkingDays",
                schema: "leave",
                table: "LeaveRequests",
                type: "integer",
                nullable: false,
                defaultValue: 62);

            migrationBuilder.AddColumn<int>(
                name: "AttachmentRetentionMonths",
                schema: "leave",
                table: "LeavePolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CarryOverExpiresFrom",
                schema: "leave",
                table: "LeavePolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CarryOverExpiry",
                schema: "leave",
                table: "LeavePolicies",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NotificationRetentionMonths",
                schema: "leave",
                table: "LeavePolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                schema: "identity",
                table: "Invitations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AnnualEntitlement",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "CarriedOverDaysLeft",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "CarryOverReminderYear",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAccountClosed",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "LastDaySetByUserId",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LastWorkingDay",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LeavingDaysTaken",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "LeavingDaysTooMany",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacementManagerId",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkingDays",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 62);

            migrationBuilder.UpdateData(
                schema: "leave",
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "AttachmentRetentionMonths", "CarryOverExpiresFrom", "CarryOverExpiry", "NotificationRetentionMonths" },
                values: new object[] { 0, 0, null, 0 });

            migrationBuilder.Sql("""
                UPDATE identity."RefreshTokens" token SET "SessionStartedAt" =
                    (SELECT min(first."CreatedAt") FROM identity."RefreshTokens" first WHERE first."FamilyId" = token."FamilyId");
                """);
            // Who has no history yet got the days of the policy. What was carried over before stays for the whole year
            migrationBuilder.Sql("""
                UPDATE leave."EmployeeProfiles" profile SET "AnnualEntitlement" = COALESCE(
                    (SELECT sum(change."Days") FROM leave."LeaveBalanceChanges" change
                     WHERE change."EmployeeProfileId" = profile."Id" AND change."Year" = profile."BalanceYear"
                       AND change."LeaveType" = 'Annual' AND change."Reason" = 1),
                    (SELECT "DefaultAnnualDays" FROM leave."LeavePolicies" WHERE "Id" = 1),
                    10);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeProfiles_LastWorkingDay",
                schema: "leave",
                table: "EmployeeProfiles",
                column: "LastWorkingDay",
                filter: "\"LastWorkingDay\" IS NOT NULL AND NOT \"IsAccountClosed\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmployeeProfiles_LastWorkingDay",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "IpAddress",
                schema: "identity",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "SessionStartedAt",
                schema: "identity",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                schema: "identity",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "CarriedOver",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "WorkingDays",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "AttachmentRetentionMonths",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "CarryOverExpiresFrom",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "CarryOverExpiry",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "NotificationRetentionMonths",
                schema: "leave",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "Name",
                schema: "identity",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "AnnualEntitlement",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "CarriedOverDaysLeft",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "CarryOverReminderYear",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "IsAccountClosed",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "LastDaySetByUserId",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "LastWorkingDay",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "LeavingDaysTaken",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "LeavingDaysTooMany",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "ReplacementManagerId",
                schema: "leave",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "WorkingDays",
                schema: "leave",
                table: "EmployeeProfiles");
        }
    }
}
