using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class LifecycleStageConfiguration : IEntityTypeConfiguration<LifecycleStage>
{
    public void Configure(EntityTypeBuilder<LifecycleStage> builder)
    {
        builder.ToTable("LifecycleStages", t =>
        {
            t.HasCheckConstraint("CK_LifecycleStages_StageOrder", "[StageOrder] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.VarietyLifecycleId)
            .IsRequired();

        builder.Property(x => x.StageOrder)
            .IsRequired();

        builder.Property(x => x.StageName)
            .HasMaxLength(LifecycleStage.MaxStageNameLength)
            .IsRequired();

        builder.Property(x => x.TechnicalGuidance);

        builder.Property(x => x.Description)
            .HasMaxLength(LifecycleStage.MaxDescriptionLength);

        builder.Property(x => x.VietGapClauseRef)
            .HasMaxLength(LifecycleStage.MaxVietGapClauseRefLength);

        builder.HasIndex(x => new { x.VarietyLifecycleId, x.StageOrder })
            .IsUnique()
            .HasDatabaseName("UQ_LifecycleStage_Order");

        builder.HasIndex(x => x.VarietyLifecycleId);

        builder.HasOne(x => x.VarietyLifecycle)
            .WithMany(x => x.Stages)
            .HasForeignKey(x => x.VarietyLifecycleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.SeasonalStages)
            .WithOne(x => x.LifecycleStage)
            .HasForeignKey(x => x.LifecycleStageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
