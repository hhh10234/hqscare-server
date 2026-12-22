using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class HarvestRecordConfiguration : IEntityTypeConfiguration<HarvestRecord>
{
    public void Configure(EntityTypeBuilder<HarvestRecord> builder)
    {
        builder.ToTable("HarvestRecords", t =>
        {
            t.HasCheckConstraint("CHK_HarvestRecords_EnteredQuantity", "[EnteredQuantity] > 0 AND [EnteredQuantity] <= 99999999999999.9999");
            t.HasCheckConstraint("CHK_HarvestRecords_TotalHarvestedQuantity", "[TotalHarvestedQuantity] > 0 AND [TotalHarvestedQuantity] <= 99999999999999.9999");
            t.HasCheckConstraint("CHK_HarvestRecords_EstimatedDiscardedQuantity", "[EstimatedDiscardedQuantity] IS NULL OR ([EstimatedDiscardedQuantity] >= 0 AND [EstimatedDiscardedQuantity] <= 99999999999999.9999)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CropSeasonId)
            .IsRequired();

        builder.Property(x => x.ZoneId)
            .IsRequired();

        builder.Property(x => x.MeasurementUnitId)
            .IsRequired();

        builder.Property(x => x.HarvestDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.EnteredQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.TotalHarvestedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.EstimatedDiscardedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.CorrectionReason)
            .HasMaxLength(HarvestRecord.MaxCorrectionReasonLength);

        builder.Property(x => x.HasPhiWarning)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.PhiWarningDetails)
            .HasMaxLength(HarvestRecord.MaxPhiWarningDetailsLength);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.CropSeasonId)
            .HasDatabaseName("IX_HarvestRecords_CropSeasonId");

        builder.HasIndex(x => x.ZoneId)
            .HasDatabaseName("IX_HarvestRecords_ZoneId");

        builder.HasIndex(x => x.MeasurementUnitId)
            .HasDatabaseName("IX_HarvestRecords_MeasurementUnitId");

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Zone)
            .WithMany()
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.MeasurementUnit)
            .WithMany()
            .HasForeignKey(x => x.MeasurementUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.GradeQuantities)
            .WithOne(x => x.HarvestRecord)
            .HasForeignKey(x => x.HarvestRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.GradeQuantities)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
