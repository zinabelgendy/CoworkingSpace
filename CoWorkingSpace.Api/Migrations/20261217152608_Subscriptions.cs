using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class Subscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BlockNote",
                table: "Workspaces",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BlockedAt",
                table: "Workspaces",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PaidUntil",
                table: "Workspaces",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionBilling",
                table: "Workspaces",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionPlan",
                table: "Workspaces",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Free");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BlockNote",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "BlockedAt",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "PaidUntil",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "SubscriptionBilling",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "SubscriptionPlan",
                table: "Workspaces");
        }
    }
}
