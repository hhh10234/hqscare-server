using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class OrchardLayoutVersionConfiguration : IEntityTypeConfiguration<OrchardLayoutVersion>
{
    public void Configure(EntityTypeBuilder<OrchardLayoutVersion> builder)
    {
        builder.ToTable("OrchardLayoutVersions", t =>
        {
            t.HasCheckConstraint(
                "CK_OrchardLayoutVersions_SourceType",
                "[SourceType] IN ('Manual', 'AutoBeforeRelocate', 'CropSeasonClosed')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.VersionNumber)
            .IsRequired();

        builder.Property(x => x.VersionName)
            .HasMaxLength(OrchardLayoutVersion.MaxVersionNameLength)
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(OrchardLayoutVersion.MaxNotesLength);

        builder.Property(x => x.SourceType)
            .HasMaxLength(OrchardLayoutVersion.MaxSourceTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.CropSeasonId);

        builder.Property(x => x.CropSeasonName)
            .HasMaxLength(OrchardLayoutVersion.MaxCropSeasonNameLength);

        builder.Property(x => x.CapturedAt)
            .IsRequired();

        builder.Property(x => x.CapturedByUserId);

        builder.Property(x => x.ZoneCount)
            .IsRequired();

        builder.Property(x => x.RowCount)
            .IsRequired();

        builder.Property(x => x.PositionCount)
            .IsRequired();

        builder.Property(x => x.ActivePlantCount)
            .IsRequired();

        builder.Property(x => x.BoundaryAreaSquareMeters);

        builder.Property(x => x.CompressedPayload)
            .HasColumnType("varbinary(max)")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.MemberOrchardId, x.VersionNumber })
            .IsUnique()
            .HasDatabaseName("UX_OrchardLayoutVersions_MemberOrchardId_VersionNumber");

        builder.HasIndex(x => new { x.MemberOrchardId, x.CapturedAt })
            .HasDatabaseName("IX_OrchardLayoutVersions_MemberOrchardId_CapturedAt");

        builder.HasIndex(x => x.CropSeasonId);

        builder.HasIndex(x => x.CapturedByUserId);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CapturedByUser)
            .WithMany()
            .HasForeignKey(x => x.CapturedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
