using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class SalesAndPlanHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LeftOutOfIncome",
                table: "Workspaces",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SalePercent",
                table: "PlanPrices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PlanChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkspaceId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Plan = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Billing = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PaidPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PaidUntil = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanChanges_Workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "PlanPrices",
                keyColumns: new[] { "Billing", "Plan" },
                keyValues: new object[] { "Monthly", "Plus" },
                column: "SalePercent",
                value: 0);

            migrationBuilder.UpdateData(
                table: "PlanPrices",
                keyColumns: new[] { "Billing", "Plan" },
                keyValues: new object[] { "Yearly", "Plus" },
                column: "SalePercent",
                value: 0);

            migrationBuilder.UpdateData(
                table: "PlanPrices",
                keyColumns: new[] { "Billing", "Plan" },
                keyValues: new object[] { "Monthly", "Pro" },
                column: "SalePercent",
                value: 0);

            migrationBuilder.UpdateData(
                table: "PlanPrices",
                keyColumns: new[] { "Billing", "Plan" },
                keyValues: new object[] { "Yearly", "Pro" },
                column: "SalePercent",
                value: 0);

            migrationBuilder.CreateIndex(
                name: "IX_PlanChanges_WorkspaceId_At",
                table: "PlanChanges",
                columns: new[] { "WorkspaceId", "At" });

            // The graph starts with what is known: the plan each one is on
            // now, from the day they took it.
            migrationBuilder.Sql("""
                INSERT INTO PlanChanges (WorkspaceId, At, [Plan], Billing, PaidPrice, PaidUntil)
                SELECT Id, TODATETIMEOFFSET(CAST(ISNULL(SubscribedOn, CreatedAt) AS datetime2), 0),
                       SubscriptionPlan, SubscriptionBilling, PaidPrice, PaidUntil
                FROM Workspaces
                WHERE SubscriptionPlan <> 'Free' AND MainWorkspaceId IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlanChanges");

            migrationBuilder.DropColumn(
                name: "LeftOutOfIncome",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "SalePercent",
                table: "PlanPrices");
        }
    }
}
