using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261126060000_AddWorkerCompletionProjection")]
public partial class AddWorkerCompletionProjection
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.12")
            .HasAnnotation("Relational:MaxIdentifierLength", 128);

        SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionDataset", b =>
        {
            b.Property<Guid>("Id")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset?>("AbortedAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset>("CreatedAt")
                .HasColumnType("datetimeoffset");

            b.Property<bool>("HasCurrent")
                .ValueGeneratedOnAdd()
                .HasColumnType("bit")
                .HasDefaultValue(false);

            b.Property<long>("HistoryCount")
                .ValueGeneratedOnAdd()
                .HasColumnType("bigint")
                .HasDefaultValue(0L);

            b.Property<string>("ManifestDigest")
                .HasMaxLength(128)
                .HasColumnType("nvarchar(128)");

            b.Property<DateTimeOffset?>("PublishedAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset?>("RetiredAt")
                .HasColumnType("datetimeoffset");

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<DateTimeOffset?>("SealedAt")
                .HasColumnType("datetimeoffset");

            b.Property<string>("SerializerVersion")
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<long>("SourceCompletionRevision")
                .HasColumnType("bigint");

            b.Property<string>("State")
                .IsRequired()
                .HasMaxLength(24)
                .HasColumnType("nvarchar(24)");

            b.Property<DateTimeOffset?>("ValidatedAt")
                .HasColumnType("datetimeoffset");

            b.HasKey("Id");

            b.HasAlternateKey("CareTaskId", "Id")
                .HasName("UQ_CompletionDataset_Task_Id");

            b.HasIndex("CareTaskId", "State")
                .HasDatabaseName("IX_CareTaskCompletionDatasets_Task_State");

            b.ToTable("CareTaskCompletionDatasets", null, t =>
            {
                t.HasCheckConstraint("CK_CareTaskCompletionDatasets_HistoryCount", "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionDatasets_SourceCompletionRevision", "[SourceCompletionRevision] >= 0 AND [SourceCompletionRevision] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionDatasets_State", "[State] IN ('Building', 'Sealed', 'Validated', 'Published', 'RetiredDeleting', 'Aborted')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionHead", b =>
        {
            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("ActiveDatasetId")
                .HasColumnType("uniqueidentifier");

            b.Property<long>("CoveredCompletionRevision")
                .ValueGeneratedOnAdd()
                .HasColumnType("bigint")
                .HasDefaultValue(0L);

            b.Property<bool>("HasCurrent")
                .ValueGeneratedOnAdd()
                .HasColumnType("bit")
                .HasDefaultValue(false);

            b.Property<long>("HistoryCount")
                .ValueGeneratedOnAdd()
                .HasColumnType("bigint")
                .HasDefaultValue(0L);

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<string>("Status")
                .IsRequired()
                .HasMaxLength(20)
                .HasColumnType("nvarchar(20)");

            b.Property<DateTimeOffset>("UpdatedAt")
                .HasColumnType("datetimeoffset");

            b.HasKey("CareTaskId");

            b.HasIndex("ActiveDatasetId")
                .HasDatabaseName("IX_CareTaskCompletionProjectionHeads_ActiveDatasetId");

            b.HasIndex("CareTaskId", "ActiveDatasetId");

            b.ToTable("CareTaskCompletionProjectionHeads", null, t =>
            {
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionHeads_CoveredRevision", "[CoveredCompletionRevision] >= 0 AND [CoveredCompletionRevision] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionHeads_HistoryCount", "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionHeads_ReadyDataset", "([Status] = 'NotReady' AND [ActiveDatasetId] IS NULL) OR ([Status] = 'Ready' AND [ActiveDatasetId] IS NOT NULL)");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionHeads_Status", "[Status] IN ('NotReady', 'Ready')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionPhoto", b =>
        {
            b.Property<Guid>("DatasetId")
                .HasColumnType("uniqueidentifier");

            b.Property<long>("RecordOrdinal")
                .HasColumnType("bigint");

            b.Property<long>("PhotoOrdinal")
                .HasColumnType("bigint");

            b.Property<Guid>("AttachmentId")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("ProvenanceKind")
                .IsRequired()
                .HasMaxLength(20)
                .HasColumnType("nvarchar(20)");

            b.Property<Guid?>("SourceOwnerUserId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("SourceWorkerSessionId")
                .HasColumnType("uniqueidentifier");

            b.HasKey("DatasetId", "RecordOrdinal", "PhotoOrdinal");

            b.HasIndex("AttachmentId")
                .HasDatabaseName("IX_CareTaskCompletionProjectionPhotos_AttachmentId");

            b.ToTable("CareTaskCompletionProjectionPhotos", null, t =>
            {
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionPhotos_Ordinals", "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [PhotoOrdinal] >= 0 AND [PhotoOrdinal] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionPhotos_ProvenanceKind", "[ProvenanceKind] IN ('WorkerSession', 'OwnerOrigin')");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionPhotos_ProvenanceMatch", "([ProvenanceKind] = 'WorkerSession' AND [SourceWorkerSessionId] IS NOT NULL AND [SourceOwnerUserId] IS NULL) OR ([ProvenanceKind] = 'OwnerOrigin' AND [SourceOwnerUserId] IS NOT NULL AND [SourceWorkerSessionId] IS NULL)");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord", b =>
        {
            b.Property<Guid>("DatasetId")
                .HasColumnType("uniqueidentifier");

            b.Property<long>("RecordOrdinal")
                .HasColumnType("bigint");

            b.Property<DateTimeOffset>("CompletedAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid?>("CompletedByWorkerId")
                .HasColumnType("uniqueidentifier");

            b.Property<int>("CompletionNotesChunkCount")
                .ValueGeneratedOnAdd()
                .HasColumnType("int")
                .HasDefaultValue(0);

            b.Property<bool>("CompletionNotesIsNull")
                .HasColumnType("bit");

            b.Property<int>("PhotoCount")
                .ValueGeneratedOnAdd()
                .HasColumnType("int")
                .HasDefaultValue(0);

            b.Property<string>("RecordKind")
                .IsRequired()
                .HasMaxLength(16)
                .HasColumnType("nvarchar(16)");

            b.Property<int>("ReworkReasonChunkCount")
                .ValueGeneratedOnAdd()
                .HasColumnType("int")
                .HasDefaultValue(0);

            b.Property<bool>("ReworkReasonIsNull")
                .HasColumnType("bit");

            b.Property<DateTimeOffset?>("ReworkRequestedAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid?>("ReworkRequestedByUserId")
                .HasColumnType("uniqueidentifier");

            b.HasKey("DatasetId", "RecordOrdinal");

            b.ToTable("CareTaskCompletionProjectionRecords", null, t =>
            {
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionRecords_Counts", "[PhotoCount] >= 0 AND [PhotoCount] <= 9007199254740991 AND [CompletionNotesChunkCount] >= 0 AND [ReworkReasonChunkCount] >= 0");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionRecords_Kind_Ordinal", "([RecordKind] = 'Current' AND [RecordOrdinal] = -1) OR ([RecordKind] = 'History' AND [RecordOrdinal] >= 0 AND [RecordOrdinal] <= 9007199254740991)");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionRecords_RecordKind", "[RecordKind] IN ('Current', 'History')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionTextChunk", b =>
        {
            b.Property<Guid>("DatasetId")
                .HasColumnType("uniqueidentifier");

            b.Property<long>("RecordOrdinal")
                .HasColumnType("bigint");

            b.Property<string>("TextField")
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<long>("ChunkOrdinal")
                .HasColumnType("bigint");

            b.Property<string>("Text")
                .IsRequired()
                .HasColumnType("nvarchar(max)");

            b.HasKey("DatasetId", "RecordOrdinal", "TextField", "ChunkOrdinal");

            b.ToTable("CareTaskCompletionProjectionTextChunks", null, t =>
            {
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionTextChunks_Ordinals", "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [ChunkOrdinal] >= 0 AND [ChunkOrdinal] <= 9007199254740991");
                t.HasCheckConstraint("CK_CareTaskCompletionProjectionTextChunks_TextField", "[TextField] IN ('completionNotes', 'reworkReason')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionDataset", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionHead", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("HQSCare.Domain.Entities.CareTaskCompletionDataset", null)
                .WithMany()
                .HasForeignKey("CareTaskId", "ActiveDatasetId")
                .HasPrincipalKey("CareTaskId", "Id")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionPhoto", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord", null)
                .WithMany()
                .HasForeignKey("DatasetId", "RecordOrdinal")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTaskCompletionDataset", null)
                .WithMany()
                .HasForeignKey("DatasetId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.CareTaskCompletionProjectionTextChunk", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord", null)
                .WithMany()
                .HasForeignKey("DatasetId", "RecordOrdinal")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });
    }
}
