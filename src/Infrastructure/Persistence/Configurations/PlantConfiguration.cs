using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PlantConfiguration : IEntityTypeConfiguration<Plant>
{
    public void Configure(EntityTypeBuilder<Plant> builder)
    {
        builder.ToTable("Plants", t =>
        {
            t.HasCheckConstraint("CK_Plants_LifecycleStatus", "[LifecycleStatus] IN ('Active', 'Dead', 'Removed', 'Ended')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PlantPositionId)
            .IsRequired();

        builder.Property(x => x.VarietyId)
            .IsRequired();

        builder.Property(x => x.PlantingDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.LifecycleStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(PlantLifecycleStatus.Active)
            .IsRequired();

        builder.Property(x => x.StatusEffectiveDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(Plant.MaxStatusReasonLength);

        builder.Property(x => x.Notes)
            .HasMaxLength(Plant.MaxNotesLength);

        builder.Property(x => x.ReplacesPlantId);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.PlantPositionId)
            .IsUnique()
            .HasFilter("[LifecycleStatus] = 'Active'")
            .HasDatabaseName("UQ_Plants_ActivePlant_Per_Position");

        builder.HasIndex(x => x.VarietyId);

        builder.HasIndex(x => x.ReplacesPlantId);

        builder.HasOne(x => x.PlantPosition)
            .WithMany(x => x.Plants)
            .HasForeignKey(x => x.PlantPositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReplacesPlant)
            .WithMany()
            .HasForeignKey(x => x.ReplacesPlantId)
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
