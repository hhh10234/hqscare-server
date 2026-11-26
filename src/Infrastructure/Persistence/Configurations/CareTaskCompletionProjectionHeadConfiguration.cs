using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskCompletionProjectionHeadConfiguration : IEntityTypeConfiguration<CareTaskCompletionProjectionHead>
{
    public void Configure(EntityTypeBuilder<CareTaskCompletionProjectionHead> builder)
    {
        builder.ToTable("CareTaskCompletionProjectionHeads", t =>
        {
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionHeads_Status",
                "[Status] IN ('NotReady', 'Ready')");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionHeads_CoveredRevision",
                "[CoveredCompletionRevision] >= 0 AND [CoveredCompletionRevision] <= 9007199254740991");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionHeads_HistoryCount",
                "[HistoryCount] >= 0 AND [HistoryCount] <= 9007199254740991");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionHeads_ReadyDataset",
                "([Status] = 'NotReady' AND [ActiveDatasetId] IS NULL) OR ([Status] = 'Ready' AND [ActiveDatasetId] IS NOT NULL)");
        });

        builder.HasKey(x => x.CareTaskId);

        builder.Property(x => x.CareTaskId)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.ActiveDatasetId);

        builder.Property(x => x.CoveredCompletionRevision)
            .HasDefaultValue(0L)
            .IsRequired();

        builder.Property(x => x.HistoryCount)
            .HasDefaultValue(0L)
            .IsRequired();

        builder.Property(x => x.HasCurrent)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.ActiveDatasetId)
            .HasDatabaseName("IX_CareTaskCompletionProjectionHeads_ActiveDatasetId");

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CareTaskCompletionDataset>()
            .WithMany()
            .HasPrincipalKey(d => new { d.CareTaskId, d.Id })
            .HasForeignKey(h => new { h.CareTaskId, h.ActiveDatasetId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
