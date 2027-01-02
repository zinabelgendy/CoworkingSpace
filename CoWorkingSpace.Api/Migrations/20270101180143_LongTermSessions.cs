using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class LongTermSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClashHandling",
                table: "WorkspaceSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Both");

            migrationBuilder.AddColumn<bool>(
                name: "StaffSeeDayLog",
                table: "WorkspaceSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "SessionChanges",
                table: "Bookings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClashHandling",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "StaffSeeDayLog",
                table: "WorkspaceSettings");

            migrationBuilder.DropColumn(
                name: "SessionChanges",
                table: "Bookings");
        }
    }
}
