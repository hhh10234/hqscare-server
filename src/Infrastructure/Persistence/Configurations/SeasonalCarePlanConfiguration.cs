using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SeasonalCarePlanConfiguration : IEntityTypeConfiguration<SeasonalCarePlan>
{
    public void Configure(EntityTypeBuilder<SeasonalCarePlan> builder)
    {
        builder.ToTable("SeasonalCarePlans", t =>
        {
            t.HasCheckConstraint("CK_SeasonalCarePlans_Version", "[AppliedLifecycleVersion] >= 1");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CropSeasonId)
            .IsRequired();

        builder.Property(x => x.VarietyLifecycleId)
            .IsRequired();

        builder.Property(x => x.ProtocolAdoptionId);

        builder.Property(x => x.AppliedLifecycleVersion)
            .IsRequired();

        builder.Property(x => x.CreatedDate)
            .HasColumnType("date")
            .IsRequired();

        builder.HasIndex(x => x.CropSeasonId)
            .IsUnique()
            .HasDatabaseName("UQ_SeasonalCarePlan_CropSeason");

        builder.HasIndex(x => x.VarietyLifecycleId);
        builder.HasIndex(x => x.ProtocolAdoptionId);

        builder.HasOne(x => x.CropSeason)
            .WithOne(x => x.CarePlan)
            .HasForeignKey<SeasonalCarePlan>(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.VarietyLifecycle)
            .WithMany()
            .HasForeignKey(x => x.VarietyLifecycleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ProtocolAdoption)
            .WithMany()
            .HasForeignKey(x => x.ProtocolAdoptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Adjustments)
            .WithOne(x => x.SeasonalCarePlan)
            .HasForeignKey(x => x.SeasonalCarePlanId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
