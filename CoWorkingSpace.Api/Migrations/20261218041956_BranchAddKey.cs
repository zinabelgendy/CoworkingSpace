using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class BranchAddKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Workspaces_MainWorkspaceId",
                table: "Workspaces");

            migrationBuilder.AddColumn<Guid>(
                name: "AddKey",
                table: "Workspaces",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_MainWorkspaceId_AddKey",
                table: "Workspaces",
                columns: new[] { "MainWorkspaceId", "AddKey" },
                unique: true,
                filter: "[AddKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Workspaces_MainWorkspaceId_AddKey",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "AddKey",
                table: "Workspaces");

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_MainWorkspaceId",
                table: "Workspaces",
                column: "MainWorkspaceId");
        }
    }
}
