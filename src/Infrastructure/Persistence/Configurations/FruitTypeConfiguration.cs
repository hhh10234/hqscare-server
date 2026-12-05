using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class FruitTypeConfiguration : IEntityTypeConfiguration<FruitType>
{
    public void Configure(EntityTypeBuilder<FruitType> builder)
    {
        builder.ToTable("FruitTypes", t =>
        {
            t.HasCheckConstraint("CK_FruitTypes_Status", "[Status] IN ('Active', 'Inactive')");
        });

        builder.HasKey(x => x.Id);

#if NAME_KEY_DROP
        NormalizedNameKeyConfiguration.Configure(builder, "UX_FruitTypes_NormalizedNameKey");
        builder.HasIndex(x => x.Name);
#else
        LegacyCatalogCodeConfiguration.Configure(builder, LegacyCatalogCodeConfiguration.Code);
        builder.HasIndex(LegacyCatalogCodeConfiguration.Code).IsUnique();
        NormalizedNameKeyConfiguration.Configure(builder);
        builder.HasIndex(x => x.Name).IsUnique();
#endif

        builder.Property(x => x.Name)
            .HasMaxLength(FruitType.MaxNameLength)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(FruitType.MaxDescriptionLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(MasterDataStatus.Active)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasMany(x => x.Varieties)
            .WithOne(v => v.FruitType)
            .HasForeignKey(v => v.FruitTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
