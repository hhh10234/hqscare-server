using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class VarietyLifecycleConfiguration : IEntityTypeConfiguration<VarietyLifecycle>
{
    public void Configure(EntityTypeBuilder<VarietyLifecycle> builder)
    {
        builder.ToTable("VarietyLifecycles", t =>
        {
            t.HasCheckConstraint("CK_VarietyLifecycles_Version", "[Version] >= 1");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.VarietyId)
            .IsRequired();

        builder.Property(x => x.Version)
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(x => x.EffectiveDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.IsCurrent)
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId, x.Version })
            .IsUnique()
            .HasDatabaseName("UQ_VarietyLifecycle_Orchard_Variety_Version");

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId })
            .IsUnique()
            .HasFilter("[IsCurrent] = 1")
            .HasDatabaseName("UQ_Current_VarietyLifecycle_Orchard_Variety");

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.VarietyId);
        builder.HasIndex(x => x.EffectiveDate);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Stages)
            .WithOne(x => x.VarietyLifecycle)
            .HasForeignKey(x => x.VarietyLifecycleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
