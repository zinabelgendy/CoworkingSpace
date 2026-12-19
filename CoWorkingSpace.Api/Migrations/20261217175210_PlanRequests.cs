using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class PlanRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RequestedAt",
                table: "Workspaces",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedBilling",
                table: "Workspaces",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedPlan",
                table: "Workspaces",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RequestedAt",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "RequestedBilling",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "RequestedPlan",
                table: "Workspaces");
        }
    }
}
