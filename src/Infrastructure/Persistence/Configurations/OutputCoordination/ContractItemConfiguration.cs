using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ContractItemConfiguration : IEntityTypeConfiguration<ContractItem>
{
    public void Configure(EntityTypeBuilder<ContractItem> builder)
    {
        builder.ToTable("ContractItems", t => t.HasCheckConstraint("CK_ContractItems_Tolerance", "[TolerancePercent] >= 0 AND [TolerancePercent] <= 20"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.QualityCriteria)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Grade)
            .HasMaxLength(100);

        builder.Property(x => x.RequiredQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.QuantityDeliveredToBuyer)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.TolerancePercent)
            .HasPrecision(5, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.AgreedUnitPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.DeliveryDeadline)
            .HasColumnType("date")
            .IsRequired();

        builder.HasOne(x => x.OutputContract)
            .WithMany(x => x.ContractItems)
            .HasForeignKey(x => x.OutputContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.FruitType)
            .WithMany()
            .HasForeignKey(x => x.FruitTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Unit)
            .WithMany()
            .HasForeignKey(x => x.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OutputContractId)
            .HasDatabaseName("IX_ContractItems_OutputContractId");

        builder.HasIndex(x => x.FruitTypeId)
            .HasDatabaseName("IX_ContractItems_FruitTypeId");

        builder.HasIndex(x => x.VarietyId)
            .HasDatabaseName("IX_ContractItems_VarietyId");

        builder.HasIndex(x => x.UnitId)
            .HasDatabaseName("IX_ContractItems_UnitId");

        builder.HasMany(x => x.DeliveryTranches)
            .WithOne()
            .HasForeignKey(x => x.ContractItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.SupplyRequestItems)
            .WithOne(x => x.ContractItem)
            .HasForeignKey(x => x.ContractItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.SupplementaryRequests)
            .WithOne(x => x.ContractItem)
            .HasForeignKey(x => x.ContractItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
