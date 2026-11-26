using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkerPhotoUploadAndBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DailyStorageIngestionLedgers",
                columns: table => new
                {
                    DateUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    IngestedBytes = table.Column<long>(type: "bigint", nullable: false),
                    MaxDailyIngestionBytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyStorageIngestionLedgers", x => x.DateUtc);
                    table.CheckConstraint(
                        "CK_DailyStorageIngestionLedgers_NonNegative",
                        "[IngestedBytes] >= 0 AND [MaxDailyIngestionBytes] > 0");
                });

            migrationBuilder.CreateTable(
                name: "StorageVolumeAccountings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    TotalAllocatedBytes = table.Column<long>(type: "bigint", nullable: false),
                    OutstandingWriterLiabilityBytes = table.Column<long>(type: "bigint", nullable: false),
                    MaxVolumeBytes = table.Column<long>(type: "bigint", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    LastPhysicalBytesObserved = table.Column<long>(type: "bigint", nullable: true),
                    LastObservedMetricTimestamp = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastTelemetryPolledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageVolumeAccountings", x => x.Id);
                    table.CheckConstraint(
                        "CK_StorageVolumeAccountings_NonNegative",
                        "[TotalAllocatedBytes] >= 0 AND [OutstandingWriterLiabilityBytes] >= 0 AND [MaxVolumeBytes] > 0");
                    table.CheckConstraint(
                        "CK_StorageVolumeAccountings_Singleton",
                        "[Id] = 1");
                });

            migrationBuilder.CreateTable(
                name: "TaskPhotoUploadReservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CurrentUserOwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "User"),
                    WorkerSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InvitationGeneration = table.Column<int>(type: "int", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    PayloadHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ChargeState = table.Column<int>(type: "int", nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StorageKey = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    ReservedBytes = table.Column<long>(type: "bigint", nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: true),
                    AttemptKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PurgeClaimedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PurgeClaimToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PurgeCompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReferencedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RequiresManualReconciliation = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskPhotoUploadReservations", x => x.Id);
                    table.CheckConstraint(
                        "CK_TaskPhotoUploadReservations_ActorType",
                        "[ActorType] IN ('User', 'WorkerToken', 'BackgroundJob')");
                    table.CheckConstraint(
                        "CK_TaskPhotoUploadReservations_ChargeState",
                        "[ChargeState] IN (0, 1, 2)");
                    table.CheckConstraint(
                        "CK_TaskPhotoUploadReservations_FileSize",
                        "[FileSize] IS NULL OR [FileSize] > 0");
                    table.CheckConstraint(
                        "CK_TaskPhotoUploadReservations_ReservedBytes",
                        "[ReservedBytes] > 0");
                    table.CheckConstraint(
                        "CK_TaskPhotoUploadReservations_Status",
                        "[Status] IN (0, 1, 2, 3, 4, 5, 6)");
                });

            migrationBuilder.CreateTable(
                name: "WorkerPhotoBindings",
                columns: table => new
                {
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkerSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvitationGeneration = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerPhotoBindings", x => x.AttachmentId);
                    table.CheckConstraint(
                        "CK_WorkerPhotoBindings_InvitationGeneration",
                        "[InvitationGeneration] > 0");
                    table.ForeignKey(
                        name: "FK_WorkerPhotoBindings_Attachments_AttachmentId",
                        column: x => x.AttachmentId,
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkerPhotoBindings_CareTasks_CareTaskId",
                        column: x => x.CareTaskId,
                        principalTable: "CareTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkerPhotoBindings_WorkerPortalSessions_WorkerSessionId",
                        column: x => x.WorkerSessionId,
                        principalTable: "WorkerPortalSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkerPhotoBindings_Workers_WorkerId",
                        column: x => x.WorkerId,
                        principalTable: "Workers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaskPhotoUploadReservations_AttachmentId",
                table: "TaskPhotoUploadReservations",
                column: "AttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskPhotoUploadReservations_TaskId_Status",
                table: "TaskPhotoUploadReservations",
                columns: new[] { "TaskId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_TaskPhotoUploadReservations_TaskId_AttemptKey",
                table: "TaskPhotoUploadReservations",
                columns: new[] { "TaskId", "AttemptKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_TaskPhotoUploadReservations_TaskId_Owner_IdempotencyKey",
                table: "TaskPhotoUploadReservations",
                columns: new[] { "TaskId", "ActorType", "CurrentUserOwnerId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL AND [WorkerSessionId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_TaskPhotoUploadReservations_Worker_IdempotencyKey",
                table: "TaskPhotoUploadReservations",
                columns: new[] { "TaskId", "ActorType", "WorkerSessionId", "InvitationGeneration", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL AND [WorkerSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WorkerPhotoBindings_Task_Session_Gen",
                table: "WorkerPhotoBindings",
                columns: new[] { "CareTaskId", "WorkerSessionId", "InvitationGeneration" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkerPhotoBindings_WorkerId",
                table: "WorkerPhotoBindings",
                column: "WorkerId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkerPhotoBindings_WorkerSessionId",
                table: "WorkerPhotoBindings",
                column: "WorkerSessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkerPhotoBindings");

            migrationBuilder.DropTable(
                name: "TaskPhotoUploadReservations");

            migrationBuilder.DropTable(
                name: "StorageVolumeAccountings");

            migrationBuilder.DropTable(
                name: "DailyStorageIngestionLedgers");
        }
    }
}
