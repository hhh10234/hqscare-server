using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputProductConfiguration : IEntityTypeConfiguration<InputProduct>
{
    public void Configure(EntityTypeBuilder<InputProduct> builder)
    {
        builder.ToTable("InputProducts", t =>
        {
            t.HasCheckConstraint("CK_InputProducts_Status", "[Status] IN ('Active', 'Inactive')");
            t.HasCheckConstraint(
                "CK_InputProducts_VietGapPermittedStatus",
                "[VietGapPermittedStatus] IN ('Permitted', 'Restricted', 'Prohibited')");
            t.HasCheckConstraint("CK_InputProducts_PreHarvestIntervalDays", "[PreHarvestIntervalDays] >= 0");
            t.HasCheckConstraint("CK_InputProducts_ReEntryIntervalHours", "[ReEntryIntervalHours] >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductName)
            .HasMaxLength(InputProduct.MaxProductNameLength)
            .IsRequired();

        builder.Property(x => x.Category)
            .HasMaxLength(InputProduct.MaxCategoryLength)
            .IsRequired();

        builder.Property(x => x.PurchasePackage)
            .HasMaxLength(InputProduct.MaxPurchasePackageLength)
            .IsRequired();

        builder.Property(x => x.Brand)
            .HasMaxLength(InputProduct.MaxBrandLength);

        builder.Property(x => x.Manufacturer)
            .HasMaxLength(InputProduct.MaxManufacturerLength);

        builder.Property(x => x.ActiveIngredient)
            .HasMaxLength(InputProduct.MaxActiveIngredientLength);

        builder.Property(x => x.RegistrationCode)
            .HasMaxLength(InputProduct.MaxRegistrationCodeLength);

        builder.Property(x => x.VietGapPermittedStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(VietGapPermittedStatus.Permitted)
            .IsRequired();

        builder.Property(x => x.PreHarvestIntervalDays)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.ReEntryIntervalHours)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.UsageRestrictionNote)
            .HasMaxLength(InputProduct.MaxUsageRestrictionNoteLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(MasterDataStatus.Active)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.ProductName, x.Manufacturer })
            .IsUnique()
            .HasDatabaseName("UQ_InputProducts_Name_Manufacturer")
            .HasFilter(null);
    }
}
