using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ZoneConfiguration : IEntityTypeConfiguration<Zone>
{
    public void Configure(EntityTypeBuilder<Zone> builder)
    {
        builder.ToTable("Zones", t =>
        {
            t.HasCheckConstraint("CK_Zones_ZonePolygon_Valid", "[ZonePolygon].STIsValid() = 1");
            t.HasCheckConstraint("CK_Zones_ZonePolygon_Srid4326", "[ZonePolygon].STSrid = 4326");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

#if NAME_KEY_DROP
        NormalizedNameKeyConfiguration.Configure(builder, "UX_Zones_MemberOrchardId_NormalizedNameKey", nameof(Zone.MemberOrchardId));
#else
        LegacyCatalogCodeConfiguration.Configure(builder, LegacyCatalogCodeConfiguration.ZoneCode);
        builder.HasIndex(nameof(Zone.MemberOrchardId), LegacyCatalogCodeConfiguration.ZoneCode).IsUnique();
        NormalizedNameKeyConfiguration.Configure(builder);
#endif

        builder.Property(x => x.ZoneName)
            .HasMaxLength(Zone.MaxZoneNameLength)
            .IsRequired();

        builder.Property(x => x.ZonePolygon)
            .HasColumnType("geometry")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasOne(x => x.MemberOrchard)
            .WithMany(x => x.Zones)
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.PlantingRows)
            .WithOne(x => x.Zone)
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
