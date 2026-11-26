using System.CodeDom.Compiler;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

/// <summary>
/// Creates Worker Portal SQL security authority tables (WorkerSecurityRoots, WorkerTaskSecurityStates,
/// WorkerPortalSessions, WorkerRejoinAdmissionReservations, WorkerRejoinRequests) and seeds default RestoreEpoch.
/// </summary>
[GeneratedCode("Microsoft.EntityFrameworkCore.Design", "10.0.12")]
public partial class AddWorkerPortalSecurityAuthority : Migration
{
    private static readonly string[] SeedRootColumns = ["Id", "DeploymentId", "RestoreEpoch", "UpdatedAt"];
    private static readonly object[] SeedRootValues =
    [
        (byte)1,
        "default",
        "epoch-1",
        new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero),
    ];
    private static readonly string[] TaskGenStateColumns = ["CareTaskId", "InvitationGeneration", "State"];
    private static readonly string[] TaskWorkerPurposeStateColumns = ["CareTaskId", "WorkerId", "Purpose", "State"];
    private static readonly string[] PurposeExpiresAtColumns = ["Purpose", "ExpiresAt"];
    private static readonly string[] TaskReceiptColumns = ["CareTaskId", "AdmissionReceiptId"];
    private static readonly string[] TaskGenStateExpiresColumns = ["CareTaskId", "InvitationGeneration", "State", "ExpiresAt"];
    private static readonly string[] TaskGenBootstrapSidColumns = ["CareTaskId", "InvitationGeneration", "RequesterBootstrapSid"];
    private static readonly string[] RejoinActiveQueueColumns = ["CareTaskId", "InvitationGeneration", "State", "CreatedAt", "Id"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WorkerSecurityRoots",
            columns: table => new
            {
                Id = table.Column<byte>(type: "tinyint", nullable: false),
                DeploymentId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                RestoreEpoch = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerSecurityRoots", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WorkerTaskSecurityStates",
            columns: table => new
            {
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InvitationGeneration = table.Column<int>(type: "int", nullable: false),
                RestoreEpoch = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                IsClosed = table.Column<bool>(type: "bit", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerTaskSecurityStates", x => x.CareTaskId);
                table.ForeignKey(
                    name: "FK_WorkerTaskSecurityStates_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "WorkerPortalSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                WorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CareTaskWorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Purpose = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                InvitationGeneration = table.Column<int>(type: "int", nullable: false),
                RestoreEpoch = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                AttemptMode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                CanonicalName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                CanonicalPhoneNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                IntentRedactedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                AdmissionReceiptId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                IssuedKid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Jti = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                NotBeforeAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                OutcomeKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                OutcomeTargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RevocationReason = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerPortalSessions", x => x.Id);
                table.CheckConstraint(
                    "CK_WorkerPortalSessions_Purpose",
                    "[Purpose] IN ('WorkerJoin', 'WorkerRecovery', 'WorkerTask')");
                table.CheckConstraint(
                    "CK_WorkerPortalSessions_State",
                    "[State] IN ('Active', 'Consumed', 'Revoked', 'Expired', 'Invalidated')");
                table.CheckConstraint(
                    "CK_WorkerPortalSessions_AttemptMode",
                    "[AttemptMode] IS NULL OR [AttemptMode] IN ('Join', 'ExplicitRejoin')");
                table.CheckConstraint(
                    "CK_WorkerPortalSessions_OutcomeKind",
                    "[OutcomeKind] IS NULL OR [OutcomeKind] IN ('SessionCommitted', 'RecoveryPending')");
                table.ForeignKey(
                    name: "FK_WorkerPortalSessions_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_WorkerPortalSessions_Workers_WorkerId",
                    column: x => x.WorkerId,
                    principalTable: "Workers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "WorkerRejoinAdmissionReservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InvitationGeneration = table.Column<int>(type: "int", nullable: false),
                RestoreEpoch = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                BootstrapSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdmissionReceiptId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConsumedRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerRejoinAdmissionReservations", x => x.Id);
                table.CheckConstraint(
                    "CK_WorkerRejoinAdmissionReservations_State",
                    "[State] IN ('Reserved', 'Consumed', 'Expired', 'Invalidated')");
                table.ForeignKey(
                    name: "FK_WorkerRejoinAdmissionReservations_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_WorkerRejoinAdmissionReservations_WorkerPortalSessions_BootstrapSessionId",
                    column: x => x.BootstrapSessionId,
                    principalTable: "WorkerPortalSessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "WorkerRejoinRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InvitationGeneration = table.Column<int>(type: "int", nullable: false),
                RestoreEpoch = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                RequesterBootstrapSid = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SeatClass = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                ReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RequestedName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                RequestedPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                SelectedWorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                DecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                EffectiveTerminalAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                PiiDeleteDueAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                PiiRedactedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RedeemedSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RecoverySessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IssuedRecoveryKid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                RecoveryJti = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecoveryExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerRejoinRequests", x => x.Id);
                table.CheckConstraint(
                    "CK_WorkerRejoinRequests_SeatClass",
                    "[SeatClass] IN ('Public', 'OwnerReserved')");
                table.CheckConstraint(
                    "CK_WorkerRejoinRequests_State",
                    "[State] IN ('Pending', 'Approved', 'Denied', 'Redeemed', 'Expired', 'Invalidated')");
                table.ForeignKey(
                    name: "FK_WorkerRejoinRequests_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_WorkerRejoinRequests_WorkerRejoinAdmissionReservations_ReservationId",
                    column: x => x.ReservationId,
                    principalTable: "WorkerRejoinAdmissionReservations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_WorkerRejoinRequests_Workers_SelectedWorkerId",
                    column: x => x.SelectedWorkerId,
                    principalTable: "Workers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "WorkerSecurityRoots",
            columns: SeedRootColumns,
            values: SeedRootValues);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPortalSessions_AdmissionReceiptId",
            table: "WorkerPortalSessions",
            column: "AdmissionReceiptId",
            unique: true,
            filter: "[AdmissionReceiptId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPortalSessions_Task_Gen_State",
            table: "WorkerPortalSessions",
            columns: TaskGenStateColumns);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPortalSessions_Task_Worker_Purpose_State",
            table: "WorkerPortalSessions",
            columns: TaskWorkerPurposeStateColumns);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPortalSessions_JoinIntentRedactionDue",
            table: "WorkerPortalSessions",
            columns: PurposeExpiresAtColumns,
            filter: "[IntentRedactedAt] IS NULL AND [CanonicalName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPortalSessions_WorkerId",
            table: "WorkerPortalSessions",
            column: "WorkerId");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinAdmissionReservations_Task_Receipt",
            table: "WorkerRejoinAdmissionReservations",
            columns: TaskReceiptColumns,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinAdmissionReservations_Task_Gen_State_Exp",
            table: "WorkerRejoinAdmissionReservations",
            columns: TaskGenStateExpiresColumns);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinAdmissionReservations_BootstrapSessionId",
            table: "WorkerRejoinAdmissionReservations",
            column: "BootstrapSessionId");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinRequests_Task_Gen_BootstrapSid",
            table: "WorkerRejoinRequests",
            columns: TaskGenBootstrapSidColumns,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinRequests_ActiveQueue",
            table: "WorkerRejoinRequests",
            columns: RejoinActiveQueueColumns);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinRequests_PiiRedactionDue",
            table: "WorkerRejoinRequests",
            column: "PiiDeleteDueAt",
            filter: "[PiiDeleteDueAt] IS NOT NULL AND [PiiRedactedAt] IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinRequests_SelectedWorkerId",
            table: "WorkerRejoinRequests",
            column: "SelectedWorkerId");

        migrationBuilder.CreateIndex(
            name: "IX_WorkerRejoinRequests_ReservationId",
            table: "WorkerRejoinRequests",
            column: "ReservationId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "WorkerRejoinRequests");
        migrationBuilder.DropTable(name: "WorkerRejoinAdmissionReservations");
        migrationBuilder.DropTable(name: "WorkerPortalSessions");
        migrationBuilder.DropTable(name: "WorkerTaskSecurityStates");
        migrationBuilder.DropTable(name: "WorkerSecurityRoots");
    }
}
