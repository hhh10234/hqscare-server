using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CarePlanAdjustmentConfiguration : IEntityTypeConfiguration<CarePlanAdjustment>
{
    public void Configure(EntityTypeBuilder<CarePlanAdjustment> builder)
    {
        builder.ToTable("CarePlanAdjustments", t =>
        {
            t.HasCheckConstraint("CK_CarePlanAdjustments_Reason", "LEN(TRIM([Reason])) > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SeasonalCarePlanId)
            .IsRequired();

        builder.Property(x => x.CareActionId)
            .IsRequired();

        builder.Property(x => x.OriginalRule)
            .IsRequired();

        builder.Property(x => x.AdjustedRule)
            .IsRequired();

        builder.Property(x => x.Reason)
            .HasMaxLength(CarePlanAdjustment.MaxReasonLength)
            .IsRequired();

        builder.Property(x => x.EffectiveDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.NewCycleIntervalDays)
            .IsRequired(false);

        builder.Property(x => x.LastTaskVerifiedDate)
            .HasColumnType("date")
            .IsRequired(false);

        builder.HasIndex(x => x.SeasonalCarePlanId);
        builder.HasIndex(x => x.CareActionId);
        builder.HasIndex(x => x.EffectiveDate);

        builder.HasOne(x => x.SeasonalCarePlan)
            .WithMany(x => x.Adjustments)
            .HasForeignKey(x => x.SeasonalCarePlanId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CareAction)
            .WithMany()
            .HasForeignKey(x => x.CareActionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
