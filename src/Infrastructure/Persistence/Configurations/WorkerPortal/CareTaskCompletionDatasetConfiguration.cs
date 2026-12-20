using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskCompletionDatasetConfiguration : IEntityTypeConfiguration<CareTaskCompletionDataset>
{
    public void Configure(EntityTypeBuilder<CareTaskCompletionDataset> builder)
    {
        builder.ToTable("CareTaskCompletionDatasets", t =>
        {
            t.HasCheckConstraint(
                "CK_CareTaskCompletionDatasets_State",
                "[State] IN ('Building', 'Sealed', 'Validated', 'Published', 'RetiredDeleting', 'Aborted')");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionDatasets_SourceCompletionRevision",
                "[SourceCompletionRevision] >= 0 AND [SourceCompletionRevision] <= 9007199254740991");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionDatasets_HistoryCount",
                "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.SourceCompletionRevision)
            .IsRequired();

        builder.Property(x => x.State)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(x => x.ManifestDigest)
            .HasMaxLength(CareTaskCompletionDataset.MaxDigestLength);

        builder.Property(x => x.SerializerVersion)
            .HasMaxLength(CareTaskCompletionDataset.MaxSerializerVersionLength);

        builder.Property(x => x.HistoryCount)
            .HasDefaultValue(0L)
            .IsRequired();

        builder.Property(x => x.HasCurrent)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.SealedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.ValidatedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.PublishedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.RetiredAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.AbortedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasAlternateKey(x => new { x.CareTaskId, x.Id })
            .HasName("UQ_CompletionDataset_Task_Id");

        builder.HasIndex(x => new { x.CareTaskId, x.State })
            .HasDatabaseName("IX_CareTaskCompletionDatasets_Task_State");

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
