using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryLotReceiptAndDisposition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots");

            migrationBuilder.AddColumn<decimal>(
                name: "DowngradedMemberPrice",
                table: "SupplyRequestItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DestroyedQuantity",
                table: "DeliveryLots",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DestructionReason",
                table: "DeliveryLots",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DowngradedQuantity",
                table: "DeliveryLots",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceiptAcknowledgedAt",
                table: "DeliveryLots",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptDisputeReason",
                table: "DeliveryLots",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceiptDisputedAt",
                table: "DeliveryLots",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceivedAt",
                table: "DeliveryLots",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedBy",
                table: "DeliveryLots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReceivedQuantity",
                table: "DeliveryLots",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReturnedQuantity",
                table: "DeliveryLots",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WeighingNote",
                table: "DeliveryLots",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplyRequestItems_DowngradedMemberPrice",
                table: "SupplyRequestItems",
                sql: "[DowngradedMemberPrice] IS NULL OR ([DowngradedMemberPrice] > 0 AND ([MemberPurchasePrice] IS NULL OR [DowngradedMemberPrice] < [MemberPurchasePrice]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Disposition",
                table: "DeliveryLots",
                sql: "([DowngradedQuantity] IS NULL OR [DowngradedQuantity] >= 0) AND ([ReturnedQuantity] IS NULL OR [ReturnedQuantity] >= 0) AND ([DestroyedQuantity] IS NULL OR [DestroyedQuantity] >= 0)");

            // AMENDMENT-v0.7 §A2 migration: lots inspected before the receipt step count as received in full when inspected.
            migrationBuilder.Sql(
                "UPDATE [DeliveryLots] SET [ReceivedQuantity] = [DeliveredQuantity], [ReceivedAt] = [InspectedAt], [ReceivedBy] = [InspectedBy] " +
                "WHERE [Status] = 2 AND [ReceivedQuantity] IS NULL;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Received",
                table: "DeliveryLots",
                sql: "[Status] IN (1,3) OR [ReceivedQuantity] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots",
                sql: "[Status] IN (1,2,3,4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplyRequestItems_DowngradedMemberPrice",
                table: "SupplyRequestItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Disposition",
                table: "DeliveryLots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Received",
                table: "DeliveryLots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots");

            // Lots received but not yet inspected go back to awaiting receipt; the old status check has no Received.
            migrationBuilder.Sql("UPDATE [DeliveryLots] SET [Status] = 1 WHERE [Status] = 4;");

            migrationBuilder.DropColumn(
                name: "DowngradedMemberPrice",
                table: "SupplyRequestItems");

            migrationBuilder.DropColumn(
                name: "DestroyedQuantity",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "DestructionReason",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "DowngradedQuantity",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceiptAcknowledgedAt",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceiptDisputeReason",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceiptDisputedAt",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceivedAt",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceivedBy",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReceivedQuantity",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "ReturnedQuantity",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "WeighingNote",
                table: "DeliveryLots");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots",
                sql: "[Status] IN (1,2,3)");
        }
    }
}
