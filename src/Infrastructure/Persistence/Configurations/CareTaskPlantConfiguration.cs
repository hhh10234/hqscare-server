using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskPlantConfiguration : IEntityTypeConfiguration<CareTaskPlant>
{
    public void Configure(EntityTypeBuilder<CareTaskPlant> builder)
    {
        builder.ToTable("CareTaskPlants");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.PlantId)
            .IsRequired();

        builder.Property(x => x.TreatedAt)
            .HasColumnType("datetimeoffset");

        builder.HasIndex(x => x.PlantId);

        builder.HasIndex(x => new { x.CareTaskId, x.PlantId })
            .IsUnique()
            .HasDatabaseName("UQ_CareTaskPlant");

        builder.HasOne(x => x.Plant)
            .WithMany()
            .HasForeignKey(x => x.PlantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
