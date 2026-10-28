using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SupplierDeliveryConfiguration : IEntityTypeConfiguration<SupplierDelivery>
{
    public void Configure(EntityTypeBuilder<SupplierDelivery> builder)
    {
        builder.ToTable("SupplierDeliveries");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.DeliveryReference)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.DeliveryDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(1000);

        builder.HasOne(x => x.InputCampaign)
            .WithMany(x => x.SupplierDeliveries)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.InputCampaignId)
            .HasDatabaseName("IX_SupplierDeliveries_InputCampaignId");

        builder.HasMany(x => x.SupplierDeliveryLines)
            .WithOne(x => x.SupplierDelivery)
            .HasForeignKey(x => x.SupplierDeliveryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.SupplierDeliveryLines)
            .HasField("_deliveryLines")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
