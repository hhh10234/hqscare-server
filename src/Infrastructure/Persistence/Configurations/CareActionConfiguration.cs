using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareActionConfiguration : IEntityTypeConfiguration<CareAction>
{
    public void Configure(EntityTypeBuilder<CareAction> builder)
    {
        builder.ToTable("CareActions", t =>
        {
            t.HasCheckConstraint("CK_CareActions_Recurrence", "[Recurrence] IN ('Recurring', 'OneTime')");
            t.HasCheckConstraint("CK_CareActions_RecurrenceRule", "([Recurrence] = 'Recurring' AND [CycleIntervalDays] IS NOT NULL AND [CycleIntervalDays] > 0 AND [Milestone] IS NULL) OR ([Recurrence] = 'OneTime' AND [Milestone] IS NOT NULL AND [CycleIntervalDays] IS NULL)");
            t.HasCheckConstraint("CK_CareActions_DefaultQuantity", "[DefaultQuantity] IS NULL OR [DefaultQuantity] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SeasonalStageId)
            .IsRequired();

        builder.Property(x => x.CareType)
            .HasMaxLength(CareAction.MaxCareTypeLength)
            .IsRequired();

        builder.Property(x => x.Recurrence)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.CycleIntervalDays);

        builder.Property(x => x.Milestone)
            .HasMaxLength(CareAction.MaxMilestoneLength);

        builder.Property(x => x.Instructions);

        builder.Property(x => x.DefaultInventoryItemId);

        builder.Property(x => x.DefaultQuantity)
            .HasPrecision(18, 4);

        builder.HasIndex(x => x.SeasonalStageId);
        builder.HasIndex(x => x.DefaultInventoryItemId);

        builder.HasOne(x => x.SeasonalStage)
            .WithMany(x => x.CareActions)
            .HasForeignKey(x => x.SeasonalStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.DefaultInventoryItem)
            .WithMany()
            .HasForeignKey(x => x.DefaultInventoryItemId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
