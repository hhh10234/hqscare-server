using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutputContractClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "SupplementaryRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "OutputContracts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosureReason",
                table: "OutputContracts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "OrchardSupplyRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosureReason",
                table: "OrchardSupplyRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutputContracts_ClosureMetadata",
                table: "OutputContracts",
                sql: "([Status] IN (3, 4) AND [ClosureReason] IS NOT NULL AND [ClosedAt] IS NOT NULL) OR ([Status] NOT IN (3, 4) AND [ClosureReason] IS NULL AND [ClosedAt] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OutputContracts_ClosureMetadata",
                table: "OutputContracts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "OutputContracts");

            migrationBuilder.DropColumn(
                name: "ClosureReason",
                table: "OutputContracts");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "OrchardSupplyRequests");

            migrationBuilder.DropColumn(
                name: "ClosureReason",
                table: "OrchardSupplyRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded')");
        }
    }
}
