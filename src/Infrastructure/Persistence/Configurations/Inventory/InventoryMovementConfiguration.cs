using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InventoryMovementConfiguration : IEntityTypeConfiguration<InventoryMovement>
{
    public void Configure(EntityTypeBuilder<InventoryMovement> builder)
    {
        builder.ToTable("InventoryMovements", t =>
        {
            t.HasCheckConstraint("CK_InventoryMovements_MovementType", "[MovementType] IN ('Receipt', 'ToolPurchase', 'Reservation', 'Release', 'Consumption', 'Return', 'Adjustment', 'ToolStatusChange', 'ReceiptCorrection')");
            t.HasCheckConstraint("CK_InventoryMovements_UnitPrice_NonNegative", "[UnitPrice] IS NULL OR [UnitPrice] >= 0");
            t.HasCheckConstraint("CK_InventoryMovements_Amount_NonNegative", "[Amount] IS NULL OR [Amount] >= 0");
            t.HasCheckConstraint("CK_InventoryMovements_QuantityPerPackage_Positive", "[QuantityPerPackage] IS NULL OR [QuantityPerPackage] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.InventoryItemId)
            .IsRequired();

        builder.Property(x => x.MovementType)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.MovementDate)
            .IsRequired();

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.PackageQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.PackageUnitId);

        builder.Property(x => x.QuantityPerPackage)
            .HasPrecision(18, 4);

        builder.Property(x => x.UnitPrice)
            .HasPrecision(18, 4);

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2);

        builder.Property(x => x.SourceType)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.SourceReferenceId);

        builder.Property(x => x.FromToolStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false);

        builder.Property(x => x.ToToolStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false);

        builder.Property(x => x.Reason)
            .HasMaxLength(500);

        builder.Property(x => x.Note)
            .HasMaxLength(500);

        builder.HasIndex(x => x.InventoryItemId);
        builder.HasIndex(x => x.MovementDate);
        builder.HasIndex(x => x.PackageUnitId);

        builder.HasOne(x => x.InventoryItem)
            .WithMany(x => x.Movements)
            .HasForeignKey(x => x.InventoryItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PackageUnit)
            .WithMany()
            .HasForeignKey(x => x.PackageUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
