using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PlantPositionConfiguration : IEntityTypeConfiguration<PlantPosition>
{
    public void Configure(EntityTypeBuilder<PlantPosition> builder)
    {
        builder.ToTable("PlantPositions", t =>
        {
            t.HasCheckConstraint("CK_PlantPositions_PositionCode_Positive", "[PositionCode] > 0");
            t.HasCheckConstraint("CK_PlantPositions_Coordinates_Valid", "[Coordinates].STIsValid() = 1");
            t.HasCheckConstraint("CK_PlantPositions_Coordinates_Srid4326", "[Coordinates].STSrid = 4326");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PlantingRowId)
            .IsRequired();

        builder.Property(x => x.PositionCode)
            .IsRequired();

        builder.Property(x => x.Coordinates)
            .HasColumnType("geometry")
            .IsRequired();

        builder.Property(x => x.IsDeleted)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.DeletedAt);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasIndex(x => new { x.PlantingRowId, x.PositionCode })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_PlantPositions_PlantingRowId_PositionCode");

        builder.HasOne(x => x.PlantingRow)
            .WithMany(x => x.Positions)
            .HasForeignKey(x => x.PlantingRowId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Plants)
            .WithOne(x => x.PlantPosition)
            .HasForeignKey(x => x.PlantPositionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
