using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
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
            t.HasCheckConstraint("CK_CareActions_EnforcementLevel", "[EnforcementLevel] IN ('Mandatory', 'Recommended', 'Advisory')");
            t.HasCheckConstraint("CK_CareActions_AllowedToleranceDays", "[AllowedToleranceDays] >= 0");
            t.HasCheckConstraint("CK_CareActions_PreHarvestCutoffDays", "[PreHarvestCutoffDays] IS NULL OR [PreHarvestCutoffDays] >= 0");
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

        builder.Property(x => x.DefaultInputProductId);

        builder.Property(x => x.DefaultQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.EnforcementLevel)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(CareEnforcementLevel.Mandatory)
            .IsRequired();

        builder.Property(x => x.VietGapCriterionCode)
            .HasMaxLength(CareAction.MaxVietGapCriterionCodeLength);

        builder.Property(x => x.AllowedToleranceDays)
            .HasDefaultValue(CareAction.DefaultAllowedToleranceDays)
            .HasSentinel(CareAction.DefaultAllowedToleranceDays)
            .IsRequired();

        builder.Property(x => x.RecommendedDosage)
            .HasMaxLength(CareAction.MaxRecommendedDosageLength);

        builder.Property(x => x.PreHarvestCutoffDays);

        builder.Property(x => x.ProtocolProductRegistrationCode).HasMaxLength(InputProduct.MaxRegistrationCodeLength);

        builder.HasIndex(x => x.SeasonalStageId);
        builder.HasIndex(x => x.DefaultInputProductId);

        builder.HasOne(x => x.SeasonalStage)
            .WithMany(x => x.CareActions)
            .HasForeignKey(x => x.SeasonalStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.DefaultInputProduct)
            .WithMany()
            .HasForeignKey(x => x.DefaultInputProductId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
