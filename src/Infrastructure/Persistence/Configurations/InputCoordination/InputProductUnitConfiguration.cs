using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputProductUnitConfiguration : IEntityTypeConfiguration<InputProductUnit>
{
    public void Configure(EntityTypeBuilder<InputProductUnit> builder)
    {
        builder.ToTable("InputProductUnits", table => table.HasCheckConstraint("CK_InputProductUnits_Roles", """
            ([IsDefaultPurchase] = 0 OR [IsPurchaseUnit] = 1) AND
            (([IsStockUnit] = 0 AND [IsPurchaseUnit] = 0 AND [ConversionFactor] IS NULL)
              OR ([ConversionFactor] IS NOT NULL AND [ConversionFactor] > 0 AND
                  (([IsStockUnit] = 1 AND [ConversionFactor] = 1)
                   OR ([IsStockUnit] = 0 AND [IsPurchaseUnit] = 1))))
            """));
        builder.HasKey(x => new { x.InputProductId, x.UnitId });
        builder.Property(x => x.ConversionFactor).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.UnitId, x.InputProductId });
        builder.HasIndex(x => x.InputProductId, "UX_InputProductUnits_Stock")
            .IsUnique().HasFilter("[IsStockUnit] = 1");
        builder.HasIndex(x => x.InputProductId, "UX_InputProductUnits_DefaultPurchase")
            .IsUnique().HasFilter("[IsDefaultPurchase] = 1");
        builder.HasOne(x => x.InputProduct).WithMany(x => x.UnitLinks)
            .HasForeignKey(x => x.InputProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Unit).WithMany(x => x.InputProductLinks)
            .HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}
