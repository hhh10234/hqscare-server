using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFe02TechnicalLedgers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Fe02NotificationJobs",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventKind = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    LeaseOwner = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseGeneration = table.Column<long>(type: "bigint", nullable: false),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fe02NotificationJobs", x => x.EventId);
                    table.CheckConstraint("CK_Fe02NotificationJobs_EventKind", "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded')");
                    table.CheckConstraint("CK_Fe02NotificationJobs_Lease", "([Status] = 'Processing' AND [LeaseOwner] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseGeneration] > 0) OR ([Status] <> 'Processing' AND [LeaseOwner] IS NULL AND [LeaseExpiresAt] IS NULL)");
                    table.CheckConstraint("CK_Fe02NotificationJobs_LeaseGeneration", "[LeaseGeneration] >= 0");
                    table.CheckConstraint("CK_Fe02NotificationJobs_Status", "[Status] IN ('Pending','Processing','Completed')");
                    table.ForeignKey(
                        name: "FK_Fe02NotificationJobs_Users_OriginalActorId",
                        column: x => x.OriginalActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StagedUploads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlobObjectKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    BlobETag = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    UploadedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    TargetContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ClaimedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StagedUploads", x => x.Id);
                    table.CheckConstraint("CK_StagedUploads_Claim", "([Status] = 'Claimed' AND [AttachmentId] IS NOT NULL AND [ClaimedAt] IS NOT NULL AND [TargetContractId] IS NOT NULL) OR ([Status] <> 'Claimed' AND [AttachmentId] IS NULL AND [ClaimedAt] IS NULL)");
                    table.CheckConstraint("CK_StagedUploads_Expiry", "[ExpiresAt] > [CreatedAt]");
                    table.CheckConstraint("CK_StagedUploads_FileSize", "[FileSize] > 0 AND [FileSize] <= 10000000");
                    table.CheckConstraint("CK_StagedUploads_FinalTarget", "[Purpose] <> 'FinalDeliveryReceipt' OR [TargetContractId] IS NOT NULL");
                    table.CheckConstraint("CK_StagedUploads_Purpose", "[Purpose] IN ('Commercial','FinalDeliveryReceipt')");
                    table.CheckConstraint("CK_StagedUploads_Status", "[Status] IN ('Uploading','Staged','Claimed','Deleting','Deleted')");
                    table.ForeignKey(
                        name: "FK_StagedUploads_Attachments_AttachmentId",
                        column: x => x.AttachmentId,
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StagedUploads_OutputContracts_TargetContractId",
                        column: x => x.TargetContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StagedUploads_Users_UploadedBy",
                        column: x => x.UploadedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Fe02NotificationRecipients",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fe02NotificationRecipients", x => new { x.EventId, x.RecipientId });
                    table.CheckConstraint("CK_Fe02NotificationRecipients_Outcome", "([Status] = 'Pending' AND [NotificationId] IS NULL AND [ProcessedAt] IS NULL) OR ([Status] = 'Delivered' AND [NotificationId] IS NOT NULL AND [ProcessedAt] IS NOT NULL) OR ([Status] = 'Skipped' AND [NotificationId] IS NULL AND [ProcessedAt] IS NOT NULL)");
                    table.CheckConstraint("CK_Fe02NotificationRecipients_Status", "[Status] IN ('Pending','Delivered','Skipped')");
                    table.ForeignKey(
                        name: "FK_Fe02NotificationRecipients_Fe02NotificationJobs_EventId",
                        column: x => x.EventId,
                        principalTable: "Fe02NotificationJobs",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Fe02NotificationRecipients_Notifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Fe02NotificationRecipients_Users_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Fe02NotificationJobs_OriginalActorId",
                table: "Fe02NotificationJobs",
                column: "OriginalActorId");

            migrationBuilder.CreateIndex(
                name: "IX_Fe02NotificationJobs_Status_LeaseExpiresAt_EventId",
                table: "Fe02NotificationJobs",
                columns: new[] { "Status", "LeaseExpiresAt", "EventId" });

            migrationBuilder.CreateIndex(
                name: "IX_Fe02NotificationRecipients_EventId_Status_RecipientId",
                table: "Fe02NotificationRecipients",
                columns: new[] { "EventId", "Status", "RecipientId" });

            migrationBuilder.CreateIndex(
                name: "IX_Fe02NotificationRecipients_NotificationId",
                table: "Fe02NotificationRecipients",
                column: "NotificationId",
                unique: true,
                filter: "[NotificationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Fe02NotificationRecipients_RecipientId",
                table: "Fe02NotificationRecipients",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_StagedUploads_AttachmentId",
                table: "StagedUploads",
                column: "AttachmentId",
                unique: true,
                filter: "[AttachmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StagedUploads_BlobObjectKey",
                table: "StagedUploads",
                column: "BlobObjectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StagedUploads_Status_ExpiresAt_Id",
                table: "StagedUploads",
                columns: new[] { "Status", "ExpiresAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StagedUploads_TargetContractId",
                table: "StagedUploads",
                column: "TargetContractId");

            migrationBuilder.CreateIndex(
                name: "IX_StagedUploads_UploadedBy",
                table: "StagedUploads",
                column: "UploadedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Downgrading committed FE-02 upload and notification ledgers is not supported. Use an approved forward migration or restore procedure.");
        }
    }
}
