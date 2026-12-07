using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCommitmentChangedNotification : Migration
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

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged') AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged','CommitmentChanged')");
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

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged') AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged')");
        }
    }
}
