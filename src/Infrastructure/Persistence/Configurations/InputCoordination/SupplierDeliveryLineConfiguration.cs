using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SupplierDeliveryLineConfiguration : IEntityTypeConfiguration<SupplierDeliveryLine>
{
    public void Configure(EntityTypeBuilder<SupplierDeliveryLine> builder)
    {
        builder.ToTable("SupplierDeliveryLines");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ReceivedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(500);

        builder.HasOne(x => x.SupplierDelivery)
            .WithMany(x => x.SupplierDeliveryLines)
            .HasForeignKey(x => x.SupplierDeliveryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CampaignItem)
            .WithMany(x => x.SupplierDeliveryLines)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SupplierDeliveryId, x.CampaignItemId })
            .IsUnique()
            .HasDatabaseName("UX_SupplierDeliveryLines_SupplierDeliveryId_CampaignItemId");

        builder.HasIndex(x => x.SupplierDeliveryId)
            .HasDatabaseName("IX_SupplierDeliveryLines_SupplierDeliveryId");

        builder.HasIndex(x => x.CampaignItemId)
            .HasDatabaseName("IX_SupplierDeliveryLines_CampaignItemId");
    }
}
