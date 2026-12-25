using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ContractDeliveryTrancheConfiguration : IEntityTypeConfiguration<ContractDeliveryTranche>
{
    public void Configure(EntityTypeBuilder<ContractDeliveryTranche> builder)
    {
        // AMENDMENT-v0.9 §7 (UC-101).
        builder.ToTable("ContractDeliveryTranches", t => t.HasCheckConstraint("CK_ContractDeliveryTranches_Quantity", "[Quantity] > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.ContractItemId, x.Sequence }).IsUnique();
    }
}
