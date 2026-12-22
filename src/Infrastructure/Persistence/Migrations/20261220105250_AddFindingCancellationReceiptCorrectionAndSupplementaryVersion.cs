using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFindingCancellationReceiptCorrectionAndSupplementaryVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovements_MovementType",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Findings_Status",
                table: "Findings");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "SupplementaryRequests",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovements_MovementType",
                table: "InventoryMovements",
                sql: "[MovementType] IN ('Receipt', 'ToolPurchase', 'Reservation', 'Release', 'Consumption', 'Return', 'Adjustment', 'ToolStatusChange', 'ReceiptCorrection')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Findings_Status",
                table: "Findings",
                sql: "[Status] IN ('OpenMonitoring', 'UnderTreatment', 'Resolved', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovements_MovementType",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Findings_Status",
                table: "Findings");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "SupplementaryRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovements_MovementType",
                table: "InventoryMovements",
                sql: "[MovementType] IN ('Receipt', 'ToolPurchase', 'Reservation', 'Release', 'Consumption', 'Return', 'Adjustment', 'ToolStatusChange')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Findings_Status",
                table: "Findings",
                sql: "[Status] IN ('OpenMonitoring', 'UnderTreatment', 'Resolved')");
        }
    }
}
