using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PlantingRowConfiguration : IEntityTypeConfiguration<PlantingRow>
{
    public void Configure(EntityTypeBuilder<PlantingRow> builder)
    {
        builder.ToTable("PlantingRows", t =>
        {
            t.HasCheckConstraint("CK_PlantingRows_RowLineGeometry_Valid", "[RowLineGeometry].STIsValid() = 1");
            t.HasCheckConstraint("CK_PlantingRows_RowLineGeometry_Srid4326", "[RowLineGeometry].STSrid = 4326");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ZoneId)
            .IsRequired();

        builder.Property(x => x.RowCode)
            .HasMaxLength(PlantingRow.MaxRowCodeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.RowName)
            .HasMaxLength(PlantingRow.MaxRowNameLength)
            .IsRequired();

        builder.Property(x => x.RowLineGeometry)
            .HasColumnType("geometry")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.ZoneId, x.RowCode })
            .IsUnique();

        builder.HasOne(x => x.Zone)
            .WithMany(x => x.PlantingRows)
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Positions)
            .WithOne(x => x.PlantingRow)
            .HasForeignKey(x => x.PlantingRowId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
