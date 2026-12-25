using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTeamLeaveLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxAwayPerDay",
                schema: "leave",
                table: "ManagerProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagerProfiles_MaxAwayPerDay",
                schema: "leave",
                table: "ManagerProfiles",
                sql: "\"MaxAwayPerDay\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_EmployeeId_EndDate",
                schema: "leave",
                table: "LeaveRequests",
                columns: new[] { "EmployeeId", "EndDate" },
                filter: "\"Status\" IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagerProfiles_MaxAwayPerDay",
                schema: "leave",
                table: "ManagerProfiles");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_EmployeeId_EndDate",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "MaxAwayPerDay",
                schema: "leave",
                table: "ManagerProfiles");
        }
    }
}
