using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOutgoingMessagesPushDraftsAndApiKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "LastSummaryOn",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SummaryEmail",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ApiKeys",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    KeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Start = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiKeys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeaveDrafts",
                schema: "leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    HalfDay = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveDrafts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutgoingMessages",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    EncryptedContent = table.Column<string>(type: "text", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutgoingMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PasswordResetRequests",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordResetRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PushSubscriptions",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Auth = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushSubscriptions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebhookDeliveries_WebhookId_DeliveredAt",
                schema: "notifications",
                table: "WebhookDeliveries",
                columns: new[] { "WebhookId", "DeliveredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationPreferences_LastSummaryOn",
                schema: "notifications",
                table: "NotificationPreferences",
                column: "LastSummaryOn",
                filter: "\"SummaryEmail\" <> 0");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_UpdatedAt_Id",
                schema: "leave",
                table: "LeaveRequests",
                columns: new[] { "UpdatedAt", "Id" },
                filter: "\"Status\" IN (1, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_ApiKeys_KeyHash",
                schema: "identity",
                table: "ApiKeys",
                column: "KeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveDrafts_EmployeeId",
                schema: "leave",
                table: "LeaveDrafts",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingMessages_NextAttemptAt",
                schema: "notifications",
                table: "OutgoingMessages",
                column: "NextAttemptAt");

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscriptions_Endpoint",
                schema: "notifications",
                table: "PushSubscriptions",
                column: "Endpoint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscriptions_UserId",
                schema: "notifications",
                table: "PushSubscriptions",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApiKeys",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "LeaveDrafts",
                schema: "leave");

            migrationBuilder.DropTable(
                name: "OutgoingMessages",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "PasswordResetRequests",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "PushSubscriptions",
                schema: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_WebhookDeliveries_WebhookId_DeliveredAt",
                schema: "notifications",
                table: "WebhookDeliveries");

            migrationBuilder.DropIndex(
                name: "IX_NotificationPreferences_LastSummaryOn",
                schema: "notifications",
                table: "NotificationPreferences");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_UpdatedAt_Id",
                schema: "leave",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "LastSummaryOn",
                schema: "notifications",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "SummaryEmail",
                schema: "notifications",
                table: "NotificationPreferences");
        }
    }
}
