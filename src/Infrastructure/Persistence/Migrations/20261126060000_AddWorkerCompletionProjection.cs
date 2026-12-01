using System.CodeDom.Compiler;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

/// <summary>
/// Adds CareTask.CompletionRevision and the five transactional Worker Portal completion projection
/// read-model tables (CareTaskCompletionDatasets, CareTaskCompletionProjectionHeads,
/// CareTaskCompletionProjectionRecords, CareTaskCompletionProjectionPhotos, and
/// CareTaskCompletionProjectionTextChunks) with safe Int64 bounds and Restrict foreign keys.
/// </summary>
[GeneratedCode("Microsoft.EntityFrameworkCore.Design", "10.0.12")]
public partial class AddWorkerCompletionProjection : Migration
{
    private static readonly string[] DatasetTaskIdColumns = ["CareTaskId", "Id"];
    private static readonly string[] HeadTaskActiveDatasetColumns = ["CareTaskId", "ActiveDatasetId"];
    private static readonly string[] DatasetTaskStateColumns = ["CareTaskId", "State"];
    private static readonly string[] RecordDatasetOrdinalColumns = ["DatasetId", "RecordOrdinal"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "CompletionRevision",
            table: "CareTasks",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddCheckConstraint(
            name: "CK_CareTasks_CompletionRevision_NonNegative",
            table: "CareTasks",
            sql: "[CompletionRevision] >= 0 AND [CompletionRevision] <= 9007199254740991");

        migrationBuilder.CreateTable(
            name: "CareTaskCompletionDatasets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SourceCompletionRevision = table.Column<long>(type: "bigint", nullable: false),
                State = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                ManifestDigest = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                SerializerVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                HistoryCount = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                HasCurrent = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                SealedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ValidatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RetiredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                AbortedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CareTaskCompletionDatasets", x => x.Id);
                table.UniqueConstraint("UQ_CompletionDataset_Task_Id", x => new { x.CareTaskId, x.Id });
                table.CheckConstraint(
                    "CK_CareTaskCompletionDatasets_State",
                    "[State] IN ('Building', 'Sealed', 'Validated', 'Published', 'RetiredDeleting', 'Aborted')");
                table.CheckConstraint(
                    "CK_CareTaskCompletionDatasets_SourceCompletionRevision",
                    "[SourceCompletionRevision] >= 0 AND [SourceCompletionRevision] <= 9007199254740991");
                table.CheckConstraint(
                    "CK_CareTaskCompletionDatasets_HistoryCount",
                    "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
                table.ForeignKey(
                    name: "FK_CareTaskCompletionDatasets_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CareTaskCompletionProjectionHeads",
            columns: table => new
            {
                CareTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ActiveDatasetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CoveredCompletionRevision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                HistoryCount = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                HasCurrent = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CareTaskCompletionProjectionHeads", x => x.CareTaskId);
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionHeads_Status",
                    "[Status] IN ('NotReady', 'Ready')");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionHeads_CoveredRevision",
                    "[CoveredCompletionRevision] >= 0 AND [CoveredCompletionRevision] <= 9007199254740991");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionHeads_HistoryCount",
                    "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionHeads_ReadyDataset",
                    "([Status] = 'NotReady' AND [ActiveDatasetId] IS NULL) OR ([Status] = 'Ready' AND [ActiveDatasetId] IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_CareTaskCompletionProjectionHeads_CareTasks_CareTaskId",
                    column: x => x.CareTaskId,
                    principalTable: "CareTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CareTaskCompletionProjectionHeads_CareTaskCompletionDatasets_CareTaskId_ActiveDatasetId",
                    columns: x => new { x.CareTaskId, x.ActiveDatasetId },
                    principalTable: "CareTaskCompletionDatasets",
                    principalColumns: DatasetTaskIdColumns,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CareTaskCompletionProjectionRecords",
            columns: table => new
            {
                DatasetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecordOrdinal = table.Column<long>(type: "bigint", nullable: false),
                RecordKind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedByWorkerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                PhotoCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                CompletionNotesIsNull = table.Column<bool>(type: "bit", nullable: false),
                CompletionNotesChunkCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                ReworkReasonIsNull = table.Column<bool>(type: "bit", nullable: false),
                ReworkReasonChunkCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                ReworkRequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ReworkRequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CareTaskCompletionProjectionRecords", x => new { x.DatasetId, x.RecordOrdinal });
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionRecords_RecordKind",
                    "[RecordKind] IN ('Current', 'History')");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionRecords_Kind_Ordinal",
                    "([RecordKind] = 'Current' AND [RecordOrdinal] = -1) OR ([RecordKind] = 'History' AND [RecordOrdinal] >= 0 AND [RecordOrdinal] <= 9007199254740991)");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionRecords_Counts",
                    "[PhotoCount] >= 0 AND [PhotoCount] <= 9007199254740991 AND [CompletionNotesChunkCount] >= 0 AND [ReworkReasonChunkCount] >= 0");
                table.ForeignKey(
                    name: "FK_CareTaskCompletionProjectionRecords_CareTaskCompletionDatasets_DatasetId",
                    column: x => x.DatasetId,
                    principalTable: "CareTaskCompletionDatasets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CareTaskCompletionProjectionPhotos",
            columns: table => new
            {
                DatasetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecordOrdinal = table.Column<long>(type: "bigint", nullable: false),
                PhotoOrdinal = table.Column<long>(type: "bigint", nullable: false),
                AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProvenanceKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                SourceWorkerSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SourceOwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey(
                    "PK_CareTaskCompletionProjectionPhotos",
                    x => new { x.DatasetId, x.RecordOrdinal, x.PhotoOrdinal });
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionPhotos_Ordinals",
                    "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [PhotoOrdinal] >= 0 AND [PhotoOrdinal] <= 9007199254740991");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionPhotos_ProvenanceKind",
                    "[ProvenanceKind] IN ('WorkerSession', 'OwnerOrigin')");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionPhotos_ProvenanceMatch",
                    "([ProvenanceKind] = 'WorkerSession' AND [SourceWorkerSessionId] IS NOT NULL AND [SourceOwnerUserId] IS NULL) OR ([ProvenanceKind] = 'OwnerOrigin' AND [SourceOwnerUserId] IS NOT NULL AND [SourceWorkerSessionId] IS NULL)");
                table.ForeignKey(
                    name: "FK_CareTaskCompletionProjectionPhotos_CareTaskCompletionProjectionRecords_DatasetId_RecordOrdinal",
                    columns: x => new { x.DatasetId, x.RecordOrdinal },
                    principalTable: "CareTaskCompletionProjectionRecords",
                    principalColumns: RecordDatasetOrdinalColumns,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CareTaskCompletionProjectionTextChunks",
            columns: table => new
            {
                DatasetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecordOrdinal = table.Column<long>(type: "bigint", nullable: false),
                TextField = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                ChunkOrdinal = table.Column<long>(type: "bigint", nullable: false),
                Text = table.Column<string>(type: "nvarchar(max)", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey(
                    "PK_CareTaskCompletionProjectionTextChunks",
                    x => new { x.DatasetId, x.RecordOrdinal, x.TextField, x.ChunkOrdinal });
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionTextChunks_Ordinals",
                    "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [ChunkOrdinal] >= 0 AND [ChunkOrdinal] <= 9007199254740991");
                table.CheckConstraint(
                    "CK_CareTaskCompletionProjectionTextChunks_TextField",
                    "[TextField] IN ('completionNotes', 'reworkReason')");
                table.ForeignKey(
                    name: "FK_CareTaskCompletionProjectionTextChunks_CareTaskCompletionProjectionRecords_DatasetId_RecordOrdinal",
                    columns: x => new { x.DatasetId, x.RecordOrdinal },
                    principalTable: "CareTaskCompletionProjectionRecords",
                    principalColumns: RecordDatasetOrdinalColumns,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CareTaskCompletionDatasets_Task_State",
            table: "CareTaskCompletionDatasets",
            columns: DatasetTaskStateColumns);

        migrationBuilder.CreateIndex(
            name: "IX_CareTaskCompletionProjectionHeads_ActiveDatasetId",
            table: "CareTaskCompletionProjectionHeads",
            column: "ActiveDatasetId");

        migrationBuilder.CreateIndex(
            name: "IX_CareTaskCompletionProjectionHeads_CareTaskId_ActiveDatasetId",
            table: "CareTaskCompletionProjectionHeads",
            columns: HeadTaskActiveDatasetColumns);

        migrationBuilder.CreateIndex(
            name: "IX_CareTaskCompletionProjectionPhotos_AttachmentId",
            table: "CareTaskCompletionProjectionPhotos",
            column: "AttachmentId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CareTaskCompletionProjectionTextChunks");

        migrationBuilder.DropTable(
            name: "CareTaskCompletionProjectionPhotos");

        migrationBuilder.DropTable(
            name: "CareTaskCompletionProjectionRecords");

        migrationBuilder.DropTable(
            name: "CareTaskCompletionProjectionHeads");

        migrationBuilder.DropTable(
            name: "CareTaskCompletionDatasets");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CareTasks_CompletionRevision_NonNegative",
            table: "CareTasks");

        migrationBuilder.DropColumn(
            name: "CompletionRevision",
            table: "CareTasks");
    }
}
