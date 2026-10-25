using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryAndExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventoryItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemType = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    ItemName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    StockUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InputProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PurchasePackage = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ConversionFactor = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 1.0m),
                    OnHandQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    ReservedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    AvailableQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    DamagedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    LostQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    RetiredQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    WeightedAverageCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryItems", x => x.Id);
                    table.CheckConstraint("CK_InventoryItems_AvailableQuantity_NonNegative", "[AvailableQuantity] >= 0");
                    table.CheckConstraint("CK_InventoryItems_ConversionFactor_Positive", "[ConversionFactor] > 0");
                    table.CheckConstraint("CK_InventoryItems_DamagedQuantity_NonNegative", "[DamagedQuantity] >= 0");
                    table.CheckConstraint("CK_InventoryItems_ItemType", "[ItemType] IN ('ConsumableMaterial', 'ReusableTool')");
                    table.CheckConstraint("CK_InventoryItems_LostQuantity_NonNegative", "[LostQuantity] >= 0");
                    table.CheckConstraint("CK_InventoryItems_ReservedQuantity_NonNegative", "[ReservedQuantity] >= 0");
                    table.CheckConstraint("CK_InventoryItems_RetiredQuantity_NonNegative", "[RetiredQuantity] >= 0");
                    table.CheckConstraint("CK_InventoryItems_Status", "[Status] IN ('Active', 'Retired')");
                    table.CheckConstraint("CK_InventoryItems_WeightedAverageCost_NonNegative", "[WeightedAverageCost] IS NULL OR [WeightedAverageCost] >= 0");
                    table.ForeignKey(
                        name: "FK_InventoryItems_InputProducts_InputProductId",
                        column: x => x.InputProductId,
                        principalTable: "InputProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryItems_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryItems_Units_StockUnitId",
                        column: x => x.StockUnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OperationalExpenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpenseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RelatedZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RelatedCropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RelatedCareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationalExpenses", x => x.Id);
                    table.CheckConstraint("CK_OperationalExpenses_Amount_NonNegative", "[Amount] >= 0");
                    table.ForeignKey(
                        name: "FK_OperationalExpenses_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OperationalExpenses_Zones_RelatedZoneId",
                        column: x => x.RelatedZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "InventoryMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementType = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    MovementDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    PackageQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SourceType = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    SourceReferenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FromToolStatus = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    ToToolStatus = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryMovements", x => x.Id);
                    table.CheckConstraint("CK_InventoryMovements_Amount_NonNegative", "[Amount] IS NULL OR [Amount] >= 0");
                    table.CheckConstraint("CK_InventoryMovements_MovementType", "[MovementType] IN ('Receipt', 'ToolPurchase', 'Reservation', 'Release', 'Consumption', 'Return', 'Adjustment', 'ToolStatusChange')");
                    table.CheckConstraint("CK_InventoryMovements_UnitPrice_NonNegative", "[UnitPrice] IS NULL OR [UnitPrice] >= 0");
                    table.ForeignKey(
                        name: "FK_InventoryMovements_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_InputProductId",
                table: "InventoryItems",
                column: "InputProductId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_MemberOrchardId",
                table: "InventoryItems",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_StockUnitId",
                table: "InventoryItems",
                column: "StockUnitId");

            migrationBuilder.CreateIndex(
                name: "UQ_InventoryItem_Orchard_Product",
                table: "InventoryItems",
                columns: new[] { "MemberOrchardId", "InputProductId" },
                unique: true,
                filter: "[InputProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_InventoryItemId",
                table: "InventoryMovements",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_MovementDate",
                table: "InventoryMovements",
                column: "MovementDate");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_ExpenseDate",
                table: "OperationalExpenses",
                column: "ExpenseDate");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_MemberOrchardId",
                table: "OperationalExpenses",
                column: "MemberOrchardId");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_RelatedCareTaskId",
                table: "OperationalExpenses",
                column: "RelatedCareTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_RelatedCropSeasonId",
                table: "OperationalExpenses",
                column: "RelatedCropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_RelatedZoneId",
                table: "OperationalExpenses",
                column: "RelatedZoneId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryMovements");

            migrationBuilder.DropTable(
                name: "OperationalExpenses");

            migrationBuilder.DropTable(
                name: "InventoryItems");
        }
    }
}
