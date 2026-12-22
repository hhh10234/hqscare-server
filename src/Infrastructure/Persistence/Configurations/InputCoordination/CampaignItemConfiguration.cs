using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CampaignItemConfiguration : IEntityTypeConfiguration<CampaignItem>
{
    public void Configure(EntityTypeBuilder<CampaignItem> builder)
    {
        builder.ToTable("CampaignItems", table => table.HasCheckConstraint(
            "CK_CampaignItems_UnitSnapshot",
            "([StockUnitIdSnapshot] IS NULL AND [ConversionFactorSnapshot] IS NULL) OR " +
            "([StockUnitIdSnapshot] IS NOT NULL AND [ConversionFactorSnapshot] IS NOT NULL " +
            "AND [ConversionFactorSnapshot] > 0 AND ([StockUnitIdSnapshot] <> [UnitId] OR [ConversionFactorSnapshot] = 1))"));

        builder.Property(x => x.ConversionFactorSnapshot).HasPrecision(18, 4);
        builder.HasIndex(x => x.StockUnitIdSnapshot);
        builder.HasOne<Unit>().WithMany()
            .HasForeignKey(x => x.StockUnitIdSnapshot)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.EstimatedUnitPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.OfferedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.PurchasedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.UnitPrice)
            .HasPrecision(18, 2);

        builder.Property(x => x.SupplierReference)
            .HasMaxLength(100);

        builder.Property(x => x.ExpectedDeliveryDate)
            .HasColumnType("date");

        builder.HasOne(x => x.InputCampaign)
            .WithMany(x => x.CampaignItems)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.InputProduct)
            .WithMany()
            .HasForeignKey(x => x.InputProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Unit)
            .WithMany()
            .HasForeignKey(x => x.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.InputCampaignId, x.InputProductId })
            .IsUnique()
            .HasDatabaseName("UX_CampaignItems_InputCampaignId_InputProductId");

        builder.HasIndex(x => x.InputProductId)
            .HasDatabaseName("IX_CampaignItems_InputProductId");

        builder.HasIndex(x => x.UnitId)
            .HasDatabaseName("IX_CampaignItems_UnitId");

        builder.HasMany(x => x.InputDemands)
            .WithOne(x => x.CampaignItem)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.SupplierDeliveryLines)
            .WithOne(x => x.CampaignItem)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.InputHandoverLines)
            .WithOne(x => x.CampaignItem)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
