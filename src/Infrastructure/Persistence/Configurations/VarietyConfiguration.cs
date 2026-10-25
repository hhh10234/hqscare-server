using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class VarietyConfiguration : IEntityTypeConfiguration<Variety>
{
    public void Configure(EntityTypeBuilder<Variety> builder)
    {
        builder.ToTable("Varieties", t =>
        {
            t.HasCheckConstraint("CK_Varieties_Status", "[Status] IN ('Active', 'Inactive')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.FruitTypeId)
            .IsRequired();

        builder.Property(x => x.Code)
            .HasMaxLength(Variety.MaxCodeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.HasIndex(x => new { x.FruitTypeId, x.Code })
            .IsUnique()
            .HasDatabaseName("UQ_Varieties_FruitType_Code");

        builder.Property(x => x.Name)
            .HasMaxLength(Variety.MaxNameLength)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(Variety.MaxDescriptionLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(MasterDataStatus.Active)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasOne(x => x.FruitType)
            .WithMany(f => f.Varieties)
            .HasForeignKey(x => x.FruitTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
