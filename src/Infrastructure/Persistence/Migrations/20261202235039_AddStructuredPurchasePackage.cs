using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStructuredPurchasePackage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PackageUnitId",
                table: "InventoryMovements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuantityPerPackage",
                table: "InventoryMovements",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PurchasePackageUnitId",
                table: "InventoryItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_PackageUnitId",
                table: "InventoryMovements",
                column: "PackageUnitId");

            // Backfill from each old receipt's own quantities, so history stays correct even when the item's default factor was edited later (SPEC §22.5).
            migrationBuilder.Sql(
                """
                UPDATE [InventoryMovements]
                SET [QuantityPerPackage] = CAST([Quantity] / [PackageQuantity] AS decimal(18,4))
                WHERE [MovementType] = 'Receipt'
                  AND [PackageQuantity] IS NOT NULL
                  AND [PackageQuantity] > 0
                  AND CAST([Quantity] / [PackageQuantity] AS decimal(18,4)) > 0;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovements_QuantityPerPackage_Positive",
                table: "InventoryMovements",
                sql: "[QuantityPerPackage] IS NULL OR [QuantityPerPackage] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_PurchasePackageUnitId",
                table: "InventoryItems",
                column: "PurchasePackageUnitId");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_Units_PurchasePackageUnitId",
                table: "InventoryItems",
                column: "PurchasePackageUnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Units_PackageUnitId",
                table: "InventoryMovements",
                column: "PackageUnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_Units_PurchasePackageUnitId",
                table: "InventoryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Units_PackageUnitId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_PackageUnitId",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovements_QuantityPerPackage_Positive",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_PurchasePackageUnitId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "PackageUnitId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "QuantityPerPackage",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "PurchasePackageUnitId",
                table: "InventoryItems");
        }
    }
}
