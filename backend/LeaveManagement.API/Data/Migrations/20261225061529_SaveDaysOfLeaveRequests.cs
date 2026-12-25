using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LeaveManagement.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class SaveDaysOfLeaveRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Days",
                schema: "leave",
                table: "LeaveRequests",
                type: "integer",
                nullable: true);

            // What these requests took from the balance: until now, weekends counted too
            migrationBuilder.Sql("""UPDATE leave."LeaveRequests" SET "Days" = "EndDate" - "StartDate" + 1""");

            // Without a default, so nothing can forget to say what a request costs
            migrationBuilder.AlterColumn<int>(
                name: "Days",
                schema: "leave",
                table: "LeaveRequests",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Days",
                schema: "leave",
                table: "LeaveRequests");
        }
    }
}
