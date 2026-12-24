using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProtectLeaveBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_IdempotencyKey",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "LeaveRequests");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "LeaveRequests",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_IdempotencyKey",
                table: "LeaveRequests",
                column: "IdempotencyKey",
                unique: true,
                filter: "\"Status\" NOT IN (3, 4)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeProfiles_LeaveBalances",
                table: "EmployeeProfiles",
                sql: "\"AnnualLeaveBalance\" >= 0 AND \"SickLeaveBalance\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_IdempotencyKey",
                table: "LeaveRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeProfiles_LeaveBalances",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "LeaveRequests");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "LeaveRequests",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_IdempotencyKey",
                table: "LeaveRequests",
                column: "IdempotencyKey",
                unique: true);
        }
    }
}
