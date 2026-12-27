using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ProtocolAdoptionConfiguration : IEntityTypeConfiguration<ProtocolAdoption>
{
    public void Configure(EntityTypeBuilder<ProtocolAdoption> builder)
    {
        builder.ToTable("ProtocolAdoptions", t =>
        {
            t.HasCheckConstraint(
                "CK_ProtocolAdoptions_AdoptionStatus",
                "[AdoptionStatus] IN ('PendingAcknowledgment', 'Adopted', 'Superseded')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.VarietyLifecycleId)
            .IsRequired();

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.AdoptionStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .HasDefaultValue(ProtocolAdoptionStatus.PendingAcknowledgment)
            .IsRequired();

        builder.Property(x => x.AssignedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.AcknowledgedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.AcknowledgedByUserId);

        builder.Property(x => x.AcknowledgmentSource)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false);

        builder.Property(x => x.FirstAppliedCropSeasonId);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.VarietyLifecycleId, x.MemberOrchardId })
            .IsUnique()
            .HasDatabaseName("UQ_ProtocolAdoptions_Lifecycle_Orchard");

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.AcknowledgedByUserId);
        builder.HasIndex(x => x.FirstAppliedCropSeasonId);

        builder.HasOne(x => x.VarietyLifecycle)
            .WithMany(v => v.Adoptions)
            .HasForeignKey(x => x.VarietyLifecycleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.AcknowledgedByUser)
            .WithMany()
            .HasForeignKey(x => x.AcknowledgedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.FirstAppliedCropSeason)
            .WithMany()
            .HasForeignKey(x => x.FirstAppliedCropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
