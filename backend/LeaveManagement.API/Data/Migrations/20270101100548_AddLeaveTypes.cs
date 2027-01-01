using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // By hand: PostgreSQL does not know which name belongs to which number
            migrationBuilder.Sql("""
                ALTER TABLE leave."LeaveRequests" ALTER COLUMN "LeaveType" TYPE character varying(40)
                USING CASE "LeaveType" WHEN 0 THEN 'Annual' WHEN 1 THEN 'Sick' ELSE 'Personal' END;
                """);

            migrationBuilder.AddColumn<string>(
                name: "OtherLeaveBalances",
                schema: "leave",
                table: "EmployeeProfiles",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "LeaveTypes",
                schema: "leave",
                columns: table => new
                {
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ThaiName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DefaultDays = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    MinNoticeDays = table.Column<int>(type: "integer", nullable: false),
                    AttachmentThresholdDays = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    CountsForTeamLimit = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveTypes", x => x.Name);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveTypes",
                schema: "leave");

            migrationBuilder.DropColumn(
                name: "OtherLeaveBalances",
                schema: "leave",
                table: "EmployeeProfiles");

            // Types that HR added become personal leave, because the version before does not know them
            migrationBuilder.Sql("""
                ALTER TABLE leave."LeaveRequests" ALTER COLUMN "LeaveType" TYPE integer
                USING CASE "LeaveType" WHEN 'Annual' THEN 0 WHEN 'Sick' THEN 1 ELSE 2 END;
                """);
        }
    }
}
