using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CropSeasonConfiguration : IEntityTypeConfiguration<CropSeason>
{
    public void Configure(EntityTypeBuilder<CropSeason> builder)
    {
        builder.ToTable("CropSeasons", t =>
        {
            t.HasCheckConstraint("CK_CropSeasons_Status", "[Status] IN ('Active', 'Closed', 'Cancelled')");
            // FE-02 AMENDMENT-v0.9 §6: the estimate is complete or absent.
            t.HasCheckConstraint("CK_CropSeasons_ExpectedYield",
                "([ExpectedYieldKg] IS NULL AND [ExpectedHarvestFrom] IS NULL AND [ExpectedHarvestTo] IS NULL) OR ([ExpectedYieldKg] > 0 AND [ExpectedHarvestTo] >= [ExpectedHarvestFrom])");
            // FE-02 AMENDMENT-v0.14: what the estimate was based on; absent for estimates entered before it.
            t.HasCheckConstraint("CK_CropSeasons_YieldOutlook",
                "([YieldOutlook] IS NULL AND [PreviousYieldKg] IS NULL) OR ([YieldOutlook] IN ('Less', 'Same', 'More') AND [PreviousYieldKg] > 0 AND [ExpectedYieldKg] IS NOT NULL)");
            t.HasCheckConstraint("CK_CropSeasons_Dates", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ZoneId)
            .IsRequired();

        builder.Property(x => x.VarietyId)
            .IsRequired();

        builder.Property(x => x.CurrentLifecycleStageId)
            .IsRequired();

        builder.Property(x => x.BaselineLifecycleId)
            .IsRequired();

        builder.Property(x => x.InitialSeasonalStageId)
            .IsRequired();

        builder.Property(x => x.SeasonName)
            .HasMaxLength(CropSeason.MaxSeasonNameLength)
            .IsRequired();

        builder.Property(x => x.StartDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.EndDate)
            .HasColumnType("date");

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(CropSeasonStatus.Active)
            .IsRequired();

        builder.Property(x => x.ExpectedYieldKg)
            .HasPrecision(18, 4);

        builder.Property(x => x.PreviousYieldKg)
            .HasPrecision(18, 4);

        builder.Property(x => x.YieldOutlook)
            .HasConversion<string>()
            .HasMaxLength(10);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.ZoneId, x.VarietyId })
            .IsUnique()
            .HasFilter("[Status] = 'Active'")
            .HasDatabaseName("UQ_ActiveCropSeason_Zone_Variety");

        builder.HasIndex(x => x.ZoneId);
        builder.HasIndex(x => x.VarietyId);
        builder.HasIndex(x => x.CurrentLifecycleStageId);
        builder.HasIndex(x => x.BaselineLifecycleId);
        builder.HasIndex(x => x.InitialSeasonalStageId);
        builder.HasIndex(x => x.StartDate);

        builder.HasOne(x => x.Zone)
            .WithMany()
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CurrentLifecycleStage)
            .WithMany()
            .HasForeignKey(x => x.CurrentLifecycleStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.BaselineLifecycle)
            .WithMany()
            .HasForeignKey(x => x.BaselineLifecycleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.InitialSeasonalStage)
            .WithMany()
            .HasForeignKey(x => x.InitialSeasonalStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CarePlan)
            .WithOne(x => x.CropSeason)
            .HasForeignKey<SeasonalCarePlan>(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Stages)
            .WithOne(x => x.CropSeason)
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
