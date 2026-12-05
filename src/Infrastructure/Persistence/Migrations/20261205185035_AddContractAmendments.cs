using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractAmendments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments");

            migrationBuilder.CreateTable(
                name: "ContractAmendments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PreviousValues = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NewValues = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AppendixAttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractAmendments", x => x.Id);
                    table.CheckConstraint("CK_ContractAmendments_Reason", "LEN(LTRIM(RTRIM([Reason]))) > 0");
                    table.ForeignKey(
                        name: "FK_ContractAmendments_Attachments_AppendixAttachmentId",
                        column: x => x.AppendixAttachmentId,
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractAmendments_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractAmendments_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_AmendmentTarget",
                table: "StagedUploads",
                sql: "[Purpose] <> 'Amendment' OR [TargetContractId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads",
                sql: "[Purpose] IN ('Commercial','FinalDeliveryReceipt','Amendment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended') AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments",
                sql: "[DocumentKind] IN ('PurchaseDocument', 'ContractDocument', 'FinalDeliveryReceipt', 'CompletionPhoto', 'FindingPhoto', 'RevenueBill', 'ContractAmendment')");

            migrationBuilder.CreateIndex(
                name: "IX_ContractAmendments_ActorId",
                table: "ContractAmendments",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractAmendments_AppendixAttachmentId",
                table: "ContractAmendments",
                column: "AppendixAttachmentId",
                unique: true,
                filter: "[AppendixAttachmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContractAmendments_OutputContractId_OccurredAt_Id",
                table: "ContractAmendments",
                columns: new[] { "OutputContractId", "OccurredAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractAmendments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_AmendmentTarget",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StagedUploads_Purpose",
                table: "StagedUploads",
                sql: "[Purpose] IN ('Commercial','FinalDeliveryReceipt')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_Detail",
                table: "Fe02NotificationJobs",
                sql: "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged') AND [Detail] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Fe02NotificationJobs_EventKind",
                table: "Fe02NotificationJobs",
                sql: "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged','CommitmentChanged')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Attachments_DocumentKind",
                table: "Attachments",
                sql: "[DocumentKind] IN ('PurchaseDocument', 'ContractDocument', 'FinalDeliveryReceipt', 'CompletionPhoto', 'FindingPhoto', 'RevenueBill')");
        }
    }
}
