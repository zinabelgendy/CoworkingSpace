using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class OvertimeSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ChargeOvertime",
                table: "WorkspaceSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeFreeMinutes",
                table: "WorkspaceSettings",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<decimal>(
                name: "OvertimeHourlyRate",
                table: "WorkspaceSettings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChargeOvertime",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "OvertimeFreeMinutes",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "OvertimeHourlyRate",
                table: "WorkspaceSettings");
        }
    }
}
