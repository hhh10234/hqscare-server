using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InventoryItemConfiguration : IEntityTypeConfiguration<InventoryItem>
{
    public void Configure(EntityTypeBuilder<InventoryItem> builder)
    {
        builder.ToTable("InventoryItems", t =>
        {
            t.HasCheckConstraint("CK_InventoryItems_ConversionFactor_Positive", "[ConversionFactor] > 0");
            t.HasCheckConstraint("CK_InventoryItems_ReservedQuantity_NonNegative", "[ReservedQuantity] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_AvailableQuantity_NonNegative", "[AvailableQuantity] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_DamagedQuantity_NonNegative", "[DamagedQuantity] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_LostQuantity_NonNegative", "[LostQuantity] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_RetiredQuantity_NonNegative", "[RetiredQuantity] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_WeightedAverageCost_NonNegative", "[WeightedAverageCost] IS NULL OR [WeightedAverageCost] >= 0");
            t.HasCheckConstraint("CK_InventoryItems_Status", "[Status] IN ('Active', 'Retired')");
            t.HasCheckConstraint("CK_InventoryItems_ItemType", "[ItemType] IN ('ConsumableMaterial', 'ReusableTool')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.ItemType)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.ItemName)
            .HasMaxLength(InventoryItem.MaxItemNameLength)
            .IsRequired();

        builder.Property(x => x.StockUnitId)
            .IsRequired();

        builder.Property(x => x.InputProductId);

        builder.Property(x => x.PurchasePackage)
            .HasMaxLength(InventoryItem.MaxPurchasePackageLength);

        builder.Property(x => x.PurchasePackageUnitId);

        builder.Property(x => x.ConversionFactor)
            .HasPrecision(18, 4)
            .HasDefaultValue(1.0m)
            .IsRequired();

        builder.Property(x => x.OnHandQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.ReservedQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.AvailableQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.DamagedQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.LostQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.RetiredQuantity)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(x => x.WeightedAverageCost)
            .HasPrecision(18, 4);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(InventoryItemStatus.Active)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.Ignore(x => x.MaterialAvailableQuantity);

        builder.HasIndex(x => new { x.MemberOrchardId, x.InputProductId })
            .IsUnique()
            .HasFilter("[InputProductId] IS NOT NULL")
            .HasDatabaseName("UQ_InventoryItem_Orchard_Product");

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.StockUnitId);
        builder.HasIndex(x => x.InputProductId);
        builder.HasIndex(x => x.PurchasePackageUnitId);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.StockUnit)
            .WithMany()
            .HasForeignKey(x => x.StockUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PurchasePackageUnit)
            .WithMany()
            .HasForeignKey(x => x.PurchasePackageUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.InputProduct)
            .WithMany()
            .HasForeignKey(x => x.InputProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Movements)
            .WithOne(x => x.InventoryItem)
            .HasForeignKey(x => x.InventoryItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
