using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SeasonalStageConfiguration : IEntityTypeConfiguration<SeasonalStage>
{
    public void Configure(EntityTypeBuilder<SeasonalStage> builder)
    {
        builder.ToTable("SeasonalStages", t =>
        {
            t.HasCheckConstraint("CK_SeasonalStages_StageOrder", "[StageOrder] > 0");
            t.HasCheckConstraint(
                "CK_SeasonalStages_ExpectedDurationDays",
                "[ExpectedDurationDays] IS NULL OR [ExpectedDurationDays] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.LifecycleStageId)
            .IsRequired();

        builder.Property(x => x.StageOrder)
            .IsRequired();

        builder.Property(x => x.StageName)
            .HasMaxLength(SeasonalStage.MaxStageNameLength)
            .IsRequired();

        builder.Property(x => x.ExpectedDurationDays);

        builder.Property(x => x.Description)
            .HasMaxLength(SeasonalStage.MaxDescriptionLength);

        builder.Property(x => x.TransitionCriteria)
            .HasMaxLength(SeasonalStage.MaxTransitionCriteriaLength);

        builder.Property(x => x.VietGapClauseRef)
            .HasMaxLength(SeasonalStage.MaxVietGapClauseRefLength);

        builder.HasIndex(x => new { x.LifecycleStageId, x.StageOrder })
            .IsUnique()
            .HasDatabaseName("UQ_SeasonalStage_Order");

        builder.HasIndex(x => x.LifecycleStageId);

        builder.HasOne(x => x.LifecycleStage)
            .WithMany(x => x.SeasonalStages)
            .HasForeignKey(x => x.LifecycleStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.CareActions)
            .WithOne(x => x.SeasonalStage)
            .HasForeignKey(x => x.SeasonalStageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
