using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ExpectedCareConfiguration : IEntityTypeConfiguration<ExpectedCare>
{
    public void Configure(EntityTypeBuilder<ExpectedCare> builder)
    {
        builder.ToTable("ExpectedCares", t =>
        {
            t.HasCheckConstraint("CK_ExpectedCares_EnforcementLevel", "[EnforcementLevel] IN ('Mandatory', 'Recommended', 'Advisory')");
            t.HasCheckConstraint(
                "CK_ExpectedCares_ComplianceStatus",
                "[ComplianceStatus] IN ('Planned', 'TaskScheduled', 'InProgress', 'Verified', 'ExceptionPending', 'ExceptionApproved')");
            t.HasCheckConstraint("CK_ExpectedCares_DueWindow", "[DueWindowEnd] >= [DueWindowStart]");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.CropSeasonStageId)
            .IsRequired();

        builder.Property(x => x.CareActionId)
            .IsRequired();

        builder.Property(x => x.ExpectedDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.EnforcementLevel)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(CareEnforcementLevel.Mandatory)
            .IsRequired();

        builder.Property(x => x.AssignedOwnerUserId);

        builder.Property(x => x.DueWindowStart)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DueWindowEnd)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.ComplianceStatus)
            .HasConversion<string>()
            .HasMaxLength(25)
            .IsUnicode(false)
            .HasDefaultValue(ExpectedCareComplianceStatus.Planned)
            .IsRequired();

        builder.HasIndex(x => x.CropSeasonStageId);
        builder.HasIndex(x => x.CareActionId);
        builder.HasIndex(x => x.ExpectedDate);
        builder.HasIndex(x => x.AssignedOwnerUserId);
        builder.HasIndex(x => new { x.EnforcementLevel, x.ComplianceStatus, x.DueWindowEnd })
            .HasDatabaseName("IX_ExpectedCares_Compliance_DueWindow");

        builder.HasOne(x => x.CropSeasonStage)
            .WithMany(x => x.ExpectedCares)
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CareAction)
            .WithMany()
            .HasForeignKey(x => x.CareActionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.AssignedOwnerUser)
            .WithMany()
            .HasForeignKey(x => x.AssignedOwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
