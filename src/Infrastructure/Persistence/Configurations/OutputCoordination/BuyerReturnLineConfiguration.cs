using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class BuyerReturnLineConfiguration : IEntityTypeConfiguration<BuyerReturnLine>
{
    public void Configure(EntityTypeBuilder<BuyerReturnLine> builder)
    {
        builder.ToTable("BuyerReturnLines", t => t.HasCheckConstraint("CK_BuyerReturnLines_Quantity", "[Quantity] > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.BuyerReturnId, x.BuyerShipmentLineId }).IsUnique();
        builder.HasOne(x => x.BuyerShipmentLine).WithMany().HasForeignKey(x => x.BuyerShipmentLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SettlementStatement>().WithMany().HasForeignKey(x => x.SettlementStatementId).OnDelete(DeleteBehavior.Restrict);
    }
}
