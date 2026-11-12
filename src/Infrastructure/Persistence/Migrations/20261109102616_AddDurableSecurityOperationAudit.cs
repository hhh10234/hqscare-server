using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDurableSecurityOperationAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SecurityOperationId",
                table: "ChangeHistories",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityOperationStep",
                table: "ChangeHistories",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SecurityOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Fingerprint = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevocationCutoff = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BusinessCommittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevocationState = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    UnlockState = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    RevocationDispatchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UnlockDispatchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevocationCompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UnlockCompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityOperations", x => x.Id);
                    table.CheckConstraint("CK_SecurityOperations_RevocationState", "[RevocationState] IN ('NotRequired', 'IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
                    table.CheckConstraint("CK_SecurityOperations_Type", "[Type] IN ('Unlock', 'ResetAccess', 'Deactivate')");
                    table.CheckConstraint("CK_SecurityOperations_UnlockState", "[UnlockState] IN ('NotRequired', 'IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
                    table.ForeignKey(
                        name: "FK_SecurityOperations_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SecurityOperations_Users_TargetUserId",
                        column: x => x.TargetUserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SecurityOperationEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Step = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    State = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityOperationEvents", x => x.Id);
                    table.CheckConstraint("CK_SecurityOperationEvents_State", "[State] IN ('IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
                    table.CheckConstraint("CK_SecurityOperationEvents_Step", "[Step] IN ('Revocation', 'Unlock')");
                    table.ForeignKey(
                        name: "FK_SecurityOperationEvents_SecurityOperations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "SecurityOperations",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChangeHistories_SecurityOperationId_SecurityOperationStep",
                table: "ChangeHistories",
                columns: new[] { "SecurityOperationId", "SecurityOperationStep" },
                unique: true,
                filter: "[SecurityOperationId] IS NOT NULL AND [SecurityOperationStep] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ChangeHistories_SecurityOperationCorrelation",
                table: "ChangeHistories",
                sql: "([SecurityOperationId] IS NULL AND [SecurityOperationStep] IS NULL) OR ([SecurityOperationId] IS NOT NULL AND [SecurityOperationStep] IS NOT NULL AND [SecurityOperationStep] IN ('BusinessCommit', 'Revocation', 'Unlock'))");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityOperationEvents_OperationId_Step_State",
                table: "SecurityOperationEvents",
                columns: new[] { "OperationId", "Step", "State" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SecurityOperations_ActorId",
                table: "SecurityOperations",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityOperations_RevocationState_CreatedAt_Id",
                table: "SecurityOperations",
                columns: new[] { "RevocationState", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityOperations_TargetUserId",
                table: "SecurityOperations",
                column: "TargetUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityOperations_UnlockState_CreatedAt_Id",
                table: "SecurityOperations",
                columns: new[] { "UnlockState", "CreatedAt", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_ChangeHistories_SecurityOperations_SecurityOperationId",
                table: "ChangeHistories",
                column: "SecurityOperationId",
                principalTable: "SecurityOperations",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChangeHistories_SecurityOperations_SecurityOperationId",
                table: "ChangeHistories");

            migrationBuilder.DropTable(
                name: "SecurityOperationEvents");

            migrationBuilder.DropTable(
                name: "SecurityOperations");

            migrationBuilder.DropIndex(
                name: "IX_ChangeHistories_SecurityOperationId_SecurityOperationStep",
                table: "ChangeHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ChangeHistories_SecurityOperationCorrelation",
                table: "ChangeHistories");

            migrationBuilder.DropColumn(
                name: "SecurityOperationId",
                table: "ChangeHistories");

            migrationBuilder.DropColumn(
                name: "SecurityOperationStep",
                table: "ChangeHistories");
        }
    }
}
