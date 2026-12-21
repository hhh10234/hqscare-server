using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class FindingConfiguration : IEntityTypeConfiguration<Finding>
{
    public void Configure(EntityTypeBuilder<Finding> builder)
    {
        builder.ToTable("Findings", t =>
        {
            t.HasCheckConstraint("CK_Findings_AffectedScope", "[AffectedScope] IN ('Zone', 'Row', 'Plant')");
            t.HasCheckConstraint("CK_Findings_Status", "[Status] IN ('OpenMonitoring', 'UnderTreatment', 'Resolved', 'Cancelled')");
            t.HasCheckConstraint("CHK_Finding_SingleTarget",
                "([AffectedScope] = 'Zone' AND [AffectedZoneId] IS NOT NULL AND [AffectedRowId] IS NULL AND [AffectedPlantId] IS NULL) OR " +
                "([AffectedScope] = 'Row' AND [AffectedRowId] IS NOT NULL AND [AffectedZoneId] IS NULL AND [AffectedPlantId] IS NULL) OR " +
                "([AffectedScope] = 'Plant' AND [AffectedPlantId] IS NOT NULL AND [AffectedZoneId] IS NULL AND [AffectedRowId] IS NULL)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.InspectionResultId);

        builder.Property(x => x.AffectedScope)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.AffectedZoneId);
        builder.Property(x => x.AffectedRowId);
        builder.Property(x => x.AffectedPlantId);

        builder.Property(x => x.Description)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(1000);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(FindingStatus.OpenMonitoring)
            .IsRequired();

        builder.Property(x => x.RecordedDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.ResolvedDate)
            .HasColumnType("date");

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.InspectionResultId);
        builder.HasIndex(x => x.AffectedZoneId);
        builder.HasIndex(x => x.AffectedRowId);
        builder.HasIndex(x => x.AffectedPlantId);
        builder.HasIndex(x => x.RecordedDate);

        builder.HasIndex(x => new { x.MemberOrchardId, x.Status })
            .HasFilter("[Status] <> 'Resolved'")
            .HasDatabaseName("IX_Findings_Unresolved");

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.InspectionResult)
            .WithMany()
            .HasForeignKey(x => x.InspectionResultId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        builder.HasOne(x => x.AffectedZone)
            .WithMany()
            .HasForeignKey(x => x.AffectedZoneId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.AffectedRow)
            .WithMany()
            .HasForeignKey(x => x.AffectedRowId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.AffectedPlant)
            .WithMany()
            .HasForeignKey(x => x.AffectedPlantId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasMany(x => x.Observations)
            .WithOne(x => x.Finding)
            .HasForeignKey(x => x.FindingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
