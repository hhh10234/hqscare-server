using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class BuyerShipmentLineConfiguration : IEntityTypeConfiguration<BuyerShipmentLine>
{
    public void Configure(EntityTypeBuilder<BuyerShipmentLine> builder)
    {
        builder.ToTable("BuyerShipmentLines", t => t.HasCheckConstraint("CK_BuyerShipmentLines_Quantity", "[Quantity] > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.BuyerShipmentId, x.DeliveryLotId }).IsUnique();
        builder.HasOne(x => x.DeliveryLot).WithMany().HasForeignKey(x => x.DeliveryLotId).OnDelete(DeleteBehavior.Restrict);
    }
}
