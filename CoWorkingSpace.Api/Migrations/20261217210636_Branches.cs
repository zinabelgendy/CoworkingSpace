using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class Branches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Workspaces_OwnerUserId",
                table: "Workspaces");

            migrationBuilder.AddColumn<int>(
                name: "MainWorkspaceId",
                table: "Workspaces",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_MainWorkspaceId",
                table: "Workspaces",
                column: "MainWorkspaceId");

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_OwnerUserId",
                table: "Workspaces",
                column: "OwnerUserId",
                unique: true,
                filter: "[MainWorkspaceId] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Workspaces_Workspaces_MainWorkspaceId",
                table: "Workspaces",
                column: "MainWorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Workspaces_Workspaces_MainWorkspaceId",
                table: "Workspaces");

            migrationBuilder.DropIndex(
                name: "IX_Workspaces_MainWorkspaceId",
                table: "Workspaces");

            migrationBuilder.DropIndex(
                name: "IX_Workspaces_OwnerUserId",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "MainWorkspaceId",
                table: "Workspaces");

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_OwnerUserId",
                table: "Workspaces",
                column: "OwnerUserId",
                unique: true);
        }
    }
}
