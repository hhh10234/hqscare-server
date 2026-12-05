using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplyRequestChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.AddColumn<decimal>(
                name: "MemberPurchasePrice",
                table: "SupplyRequestItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "Fe02NotificationJobs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplyRequestItems_MemberPurchasePrice",
                table: "SupplyRequestItems",
                sql: "[MemberPurchasePrice] IS NULL OR [MemberPurchasePrice] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] = 'SupplyRequestChanged' AND [Detail] IS NOT NULL) OR ([EventKind] <> 'SupplyRequestChanged' AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplyRequestItems_MemberPurchasePrice",
                table: "SupplyRequestItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropColumn(
                name: "MemberPurchasePrice",
                table: "SupplyRequestItems");

            migrationBuilder.DropColumn(
                name: "Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded')");
        }
    }
}
