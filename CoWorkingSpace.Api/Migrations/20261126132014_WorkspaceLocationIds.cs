using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class WorkspaceLocationIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "City",
                table: "Workspaces",
                newName: "LegacyCity");

            migrationBuilder.RenameColumn(
                name: "Country",
                table: "Workspaces",
                newName: "LegacyCountry");

            migrationBuilder.AlterColumn<string>(
                name: "LegacyCity",
                table: "Workspaces",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "LegacyCountry",
                table: "Workspaces",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<int>(
                name: "CityId",
                table: "Workspaces",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CountryId",
                table: "Workspaces",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CityId",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "CountryId",
                table: "Workspaces");

            migrationBuilder.Sql("UPDATE [Workspaces] SET [LegacyCity] = N'' WHERE [LegacyCity] IS NULL; UPDATE [Workspaces] SET [LegacyCountry] = N'' WHERE [LegacyCountry] IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "LegacyCity",
                table: "Workspaces",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "LegacyCountry",
                table: "Workspaces",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.RenameColumn(
                name: "LegacyCity",
                table: "Workspaces",
                newName: "City");

            migrationBuilder.RenameColumn(
                name: "LegacyCountry",
                table: "Workspaces",
                newName: "Country");
        }
    }
}
