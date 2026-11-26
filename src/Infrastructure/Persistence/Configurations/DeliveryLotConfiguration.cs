using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class DeliveryLotConfiguration : IEntityTypeConfiguration<DeliveryLot>
{
    public void Configure(EntityTypeBuilder<DeliveryLot> builder)
    {
        builder.ToTable("DeliveryLots");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.LotCode)
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.DeliveryDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DeliveredQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.DeliveryInformation)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.DeliveredAt)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.AcceptedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.RejectedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.QualityResult)
            .HasMaxLength(500);

        builder.Property(x => x.Grade)
            .HasMaxLength(100);

        builder.Property(x => x.RejectionReason)
            .HasMaxLength(500);

        builder.Property(x => x.InspectedAt);

        builder.Property(x => x.InspectedBy);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SupplyRequestItem)
            .WithMany(x => x.DeliveryLots)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Zone)
            .WithMany()
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.HarvestRecord)
            .WithMany()
            .HasForeignKey(x => x.HarvestRecordId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.SupplementaryRequest)
            .WithMany(x => x.DeliveryLots)
            .HasForeignKey(x => x.SupplementaryRequestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.LotCode)
            .IsUnique()
            .HasDatabaseName("UX_DeliveryLots_LotCode");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_DeliveryLots_MemberOrchardId");

        builder.HasIndex(x => x.SupplyRequestItemId)
            .HasDatabaseName("IX_DeliveryLots_SupplyRequestItemId");

        builder.HasIndex(x => x.CropSeasonId)
            .HasDatabaseName("IX_DeliveryLots_CropSeasonId");

        builder.HasIndex(x => x.ZoneId)
            .HasDatabaseName("IX_DeliveryLots_ZoneId");

        builder.HasIndex(x => x.HarvestRecordId)
            .HasDatabaseName("IX_DeliveryLots_HarvestRecordId");

        builder.HasIndex(x => x.SupplementaryRequestId)
            .HasDatabaseName("IX_DeliveryLots_SupplementaryRequestId");
    }
}
