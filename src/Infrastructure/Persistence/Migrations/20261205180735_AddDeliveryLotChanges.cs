using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryLotChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "DeliveryLots",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAt",
                table: "DeliveryLots",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryTripReference",
                table: "DeliveryLots",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged') AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Cancellation",
                table: "DeliveryLots",
                sql: "([Status] = 3 AND [CancellationReason] IS NOT NULL AND [CancelledAt] IS NOT NULL) OR ([Status] <> 3 AND [CancellationReason] IS NULL AND [CancelledAt] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots",
                sql: "[Status] IN (1,2,3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Cancellation",
                table: "DeliveryLots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryLots_Status",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "DeliveryTripReference",
                table: "DeliveryLots");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] = 'SupplyRequestChanged' AND [Detail] IS NOT NULL) OR ([EventKind] <> 'SupplyRequestChanged' AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged')");
        }
    }
}
