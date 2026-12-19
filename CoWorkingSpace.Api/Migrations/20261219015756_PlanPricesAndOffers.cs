using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class PlanPricesAndOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PaidPrice",
                table: "Workspaces",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequestedFreeMonths",
                table: "Workspaces",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RequestedPrice",
                table: "Workspaces",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlanPrices",
                columns: table => new
                {
                    Plan = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Billing = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    FreeMonths = table.Column<int>(type: "int", nullable: false),
                    OfferEndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanPrices", x => new { x.Plan, x.Billing });
                });

            migrationBuilder.InsertData(
                table: "PlanPrices",
                columns: new[] { "Billing", "Plan", "FreeMonths", "OfferEndsOn", "Price", "UpdatedAt" },
                values: new object[,]
                {
                    { "Monthly", "Plus", 0, null, 999m, null },
                    { "Yearly", "Plus", 0, null, 9990m, null },
                    { "Monthly", "Pro", 0, null, 1999m, null },
                    { "Yearly", "Pro", 0, null, 19990m, null }
                });

            // Whoever pays or asked already keeps today's price until they renew.
            migrationBuilder.Sql("""
                UPDATE w SET PaidPrice = p.Price
                FROM Workspaces w JOIN PlanPrices p
                  ON p.[Plan] = w.SubscriptionPlan AND p.Billing = ISNULL(w.SubscriptionBilling, 'Monthly')
                WHERE w.SubscriptionPlan <> 'Free' AND w.PaidPrice IS NULL;
                UPDATE w SET RequestedPrice = p.Price, RequestedFreeMonths = 0
                FROM Workspaces w JOIN PlanPrices p
                  ON p.[Plan] = w.RequestedPlan AND p.Billing = ISNULL(w.RequestedBilling, 'Monthly')
                WHERE w.RequestedPlan IS NOT NULL AND w.RequestedPrice IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlanPrices");

            migrationBuilder.DropColumn(
                name: "PaidPrice",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "RequestedFreeMonths",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "RequestedPrice",
                table: "Workspaces");
        }
    }
}
