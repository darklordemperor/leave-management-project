using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveCancellationRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                schema: "leave",
                table: "LeaveRequests",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancellationRequestedAt",
                schema: "leave",
                table: "LeaveRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_EmployeeId_CancellationRequestedAt",
                schema: "leave",
                table: "LeaveRequests",
                columns: new[] { "EmployeeId", "CancellationRequestedAt" },
                filter: "\"Status\" = 1 AND \"CancellationRequestedAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_EmployeeId_CancellationRequestedAt",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "CancellationRequestedAt",
                schema: "leave",
                table: "LeaveRequests");
        }
    }
}
