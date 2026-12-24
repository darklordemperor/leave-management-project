using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class SplitIntoModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ActivityLogs_Users_ActorUserId",
                table: "ActivityLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeProfiles_Users_ManagerId",
                table: "EmployeeProfiles");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeProfiles_Users_UserId",
                table: "EmployeeProfiles");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequests_Users_EmployeeId",
                table: "LeaveRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_ManagerProfiles_Users_UserId",
                table: "ManagerProfiles");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_LeaveRequests_LeaveRequestId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_LeaveRequestId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_ActivityLogs_ActorUserId",
                table: "ActivityLogs");

            migrationBuilder.EnsureSchema(
                name: "leave");

            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.EnsureSchema(
                name: "messaging");

            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.RenameTable(
                name: "Users",
                newName: "Users",
                newSchema: "identity");

            migrationBuilder.RenameTable(
                name: "RefreshTokens",
                newName: "RefreshTokens",
                newSchema: "identity");

            migrationBuilder.RenameTable(
                name: "OutboxEvents",
                newName: "OutboxEvents",
                newSchema: "messaging");

            migrationBuilder.RenameTable(
                name: "Notifications",
                newName: "Notifications",
                newSchema: "notifications");

            migrationBuilder.RenameTable(
                name: "ManagerProfiles",
                newName: "ManagerProfiles",
                newSchema: "leave");

            migrationBuilder.RenameTable(
                name: "LeaveRequests",
                newName: "LeaveRequests",
                newSchema: "leave");

            migrationBuilder.RenameTable(
                name: "EmployeeProfiles",
                newName: "EmployeeProfiles",
                newSchema: "leave");

            migrationBuilder.RenameTable(
                name: "ActivityLogs",
                newName: "ActivityLogs",
                newSchema: "leave");

            migrationBuilder.AddColumn<string>(
                name: "Topic",
                schema: "messaging",
                table: "OutboxEvents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            // Events that still wait for Kafka would otherwise have nowhere to go
            migrationBuilder.Sql("""UPDATE messaging."OutboxEvents" SET "Topic" = 'leave-events';""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Topic",
                schema: "messaging",
                table: "OutboxEvents");

            migrationBuilder.RenameTable(
                name: "Users",
                schema: "identity",
                newName: "Users");

            migrationBuilder.RenameTable(
                name: "RefreshTokens",
                schema: "identity",
                newName: "RefreshTokens");

            migrationBuilder.RenameTable(
                name: "OutboxEvents",
                schema: "messaging",
                newName: "OutboxEvents");

            migrationBuilder.RenameTable(
                name: "Notifications",
                schema: "notifications",
                newName: "Notifications");

            migrationBuilder.RenameTable(
                name: "ManagerProfiles",
                schema: "leave",
                newName: "ManagerProfiles");

            migrationBuilder.RenameTable(
                name: "LeaveRequests",
                schema: "leave",
                newName: "LeaveRequests");

            migrationBuilder.RenameTable(
                name: "EmployeeProfiles",
                schema: "leave",
                newName: "EmployeeProfiles");

            migrationBuilder.RenameTable(
                name: "ActivityLogs",
                schema: "leave",
                newName: "ActivityLogs");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_LeaveRequestId",
                table: "Notifications",
                column: "LeaveRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ActivityLogs_ActorUserId",
                table: "ActivityLogs",
                column: "ActorUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_ActivityLogs_Users_ActorUserId",
                table: "ActivityLogs",
                column: "ActorUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeProfiles_Users_ManagerId",
                table: "EmployeeProfiles",
                column: "ManagerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeProfiles_Users_UserId",
                table: "EmployeeProfiles",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequests_Users_EmployeeId",
                table: "LeaveRequests",
                column: "EmployeeId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ManagerProfiles_Users_UserId",
                table: "ManagerProfiles",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_LeaveRequests_LeaveRequestId",
                table: "Notifications",
                column: "LeaveRequestId",
                principalTable: "LeaveRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
