using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEmailConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EmailCodeAttempts",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "EmailCodeHash",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmailCodeSentAt",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmailConfirmedAt",
                schema: "notifications",
                table: "NotificationPreferences",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailCodeAttempts",
                schema: "notifications",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "EmailCodeHash",
                schema: "notifications",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "EmailCodeSentAt",
                schema: "notifications",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "EmailConfirmedAt",
                schema: "notifications",
                table: "NotificationPreferences");
        }
    }
}
