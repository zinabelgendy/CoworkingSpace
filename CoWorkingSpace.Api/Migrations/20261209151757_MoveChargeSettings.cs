using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class MoveChargeSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ChargeOnMove",
                table: "WorkspaceSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "MoveFreeMinutes",
                table: "WorkspaceSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "MoveHourlyRate",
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
                name: "ChargeOnMove",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "MoveFreeMinutes",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "MoveHourlyRate",
                table: "WorkspaceSettings");
        }
    }
}
