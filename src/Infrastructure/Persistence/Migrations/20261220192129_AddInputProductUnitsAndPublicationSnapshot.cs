using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInputProductUnitsAndPublicationSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ConversionFactorSnapshot",
                table: "CampaignItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StockUnitIdSnapshot",
                table: "CampaignItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InputProductUnits",
                columns: table => new
                {
                    InputProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsStockUnit = table.Column<bool>(type: "bit", nullable: false),
                    IsPurchaseUnit = table.Column<bool>(type: "bit", nullable: false),
                    ConversionFactor = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    IsDefaultPurchase = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputProductUnits", x => new { x.InputProductId, x.UnitId });
                    table.CheckConstraint("CK_InputProductUnits_Roles", "([IsDefaultPurchase] = 0 OR [IsPurchaseUnit] = 1) AND\n(([IsStockUnit] = 0 AND [IsPurchaseUnit] = 0 AND [ConversionFactor] IS NULL)\n  OR ([ConversionFactor] IS NOT NULL AND [ConversionFactor] > 0 AND\n      (([IsStockUnit] = 1 AND [ConversionFactor] = 1)\n       OR ([IsStockUnit] = 0 AND [IsPurchaseUnit] = 1))))");
                    table.ForeignKey(
                        name: "FK_InputProductUnits_InputProducts_InputProductId",
                        column: x => x.InputProductId,
                        principalTable: "InputProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InputProductUnits_Units_UnitId",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CampaignItems_StockUnitIdSnapshot",
                table: "CampaignItems",
                column: "StockUnitIdSnapshot");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CampaignItems_UnitSnapshot",
                table: "CampaignItems",
                sql: "([StockUnitIdSnapshot] IS NULL AND [ConversionFactorSnapshot] IS NULL) OR ([StockUnitIdSnapshot] IS NOT NULL AND [ConversionFactorSnapshot] IS NOT NULL AND [ConversionFactorSnapshot] > 0 AND ([StockUnitIdSnapshot] <> [UnitId] OR [ConversionFactorSnapshot] = 1))");

            migrationBuilder.CreateIndex(
                name: "IX_InputProductUnits_UnitId_InputProductId",
                table: "InputProductUnits",
                columns: new[] { "UnitId", "InputProductId" });

            migrationBuilder.CreateIndex(
                name: "UX_InputProductUnits_DefaultPurchase",
                table: "InputProductUnits",
                column: "InputProductId",
                unique: true,
                filter: "[IsDefaultPurchase] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_InputProductUnits_Stock",
                table: "InputProductUnits",
                column: "InputProductId",
                unique: true,
                filter: "[IsStockUnit] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_CampaignItems_Units_StockUnitIdSnapshot",
                table: "CampaignItems",
                column: "StockUnitIdSnapshot",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CampaignItems_Units_StockUnitIdSnapshot",
                table: "CampaignItems");

            migrationBuilder.DropTable(
                name: "InputProductUnits");

            migrationBuilder.DropIndex(
                name: "IX_CampaignItems_StockUnitIdSnapshot",
                table: "CampaignItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CampaignItems_UnitSnapshot",
                table: "CampaignItems");

            migrationBuilder.DropColumn(
                name: "ConversionFactorSnapshot",
                table: "CampaignItems");

            migrationBuilder.DropColumn(
                name: "StockUnitIdSnapshot",
                table: "CampaignItems");
        }
    }
}
