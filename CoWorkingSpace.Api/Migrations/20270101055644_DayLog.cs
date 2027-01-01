using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class DayLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AddPastVisits",
                table: "WorkspaceSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Staff");

            migrationBuilder.AddColumn<decimal>(
                name: "Owed",
                table: "Visits",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "BookingId",
                table: "MoneyEntries",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisitId",
                table: "MoneyEntries",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AddPastVisits",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "Owed",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "BookingId",
                table: "MoneyEntries");

            migrationBuilder.DropColumn(
                name: "VisitId",
                table: "MoneyEntries");
        }
    }
}
