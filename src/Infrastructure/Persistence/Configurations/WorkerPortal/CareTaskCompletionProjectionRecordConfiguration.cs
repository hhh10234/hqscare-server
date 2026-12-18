using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskCompletionProjectionRecordConfiguration : IEntityTypeConfiguration<CareTaskCompletionProjectionRecord>
{
    public void Configure(EntityTypeBuilder<CareTaskCompletionProjectionRecord> builder)
    {
        builder.ToTable("CareTaskCompletionProjectionRecords", t =>
        {
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionRecords_RecordKind",
                "[RecordKind] IN ('Current', 'History')");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionRecords_Kind_Ordinal",
                "([RecordKind] = 'Current' AND [RecordOrdinal] = -1) OR ([RecordKind] = 'History' AND [RecordOrdinal] >= 0 AND [RecordOrdinal] <= 9007199254740991)");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionRecords_Counts",
                "[PhotoCount] >= 0 AND [PhotoCount] <= 9007199254740991 AND [CompletionNotesChunkCount] >= 0 AND [ReworkReasonChunkCount] >= 0");
        });

        builder.HasKey(x => new { x.DatasetId, x.RecordOrdinal });

        builder.Property(x => x.DatasetId)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.RecordOrdinal)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.RecordKind)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.CompletedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.CompletedByWorkerId);

        builder.Property(x => x.PhotoCount)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.CompletionNotesIsNull)
            .IsRequired();

        builder.Property(x => x.CompletionNotesChunkCount)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.ReworkReasonIsNull)
            .IsRequired();

        builder.Property(x => x.ReworkReasonChunkCount)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.ReworkRequestedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.ReworkRequestedByUserId);

        builder.HasOne<CareTaskCompletionDataset>()
            .WithMany()
            .HasForeignKey(x => x.DatasetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
