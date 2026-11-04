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

        builder.Property(x => x.Code)
            .HasMaxLength(FruitType.MaxCodeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.HasIndex(x => x.Code)
            .IsUnique();

        builder.Property(x => x.Name)
            .HasMaxLength(FruitType.MaxNameLength)
            .IsRequired();

        builder.HasIndex(x => x.Name)
            .IsUnique();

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
