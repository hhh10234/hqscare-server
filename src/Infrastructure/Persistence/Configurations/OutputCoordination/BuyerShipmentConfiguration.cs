using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class BuyerShipmentConfiguration : IEntityTypeConfiguration<BuyerShipment>
{
    public void Configure(EntityTypeBuilder<BuyerShipment> builder)
    {
        // AMENDMENT-v0.9 §2 (UC-095).
        builder.ToTable("BuyerShipments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ShipmentCode).HasMaxLength(BuyerShipment.MaxShipmentCodeLength).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(BuyerShipment.MaxNoteLength);
        builder.HasIndex(x => new { x.OutputContractId, x.ShipmentCode }).IsUnique().HasDatabaseName("UX_BuyerShipments_Contract_Code");
        builder.HasOne(x => x.OutputContract).WithMany().HasForeignKey(x => x.OutputContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne(x => x.BuyerShipment).HasForeignKey(x => x.BuyerShipmentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Returns).WithOne(x => x.BuyerShipment).HasForeignKey(x => x.BuyerShipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
