using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InspectionResultConfiguration : IEntityTypeConfiguration<InspectionResult>
{
    public void Configure(EntityTypeBuilder<InspectionResult> builder)
    {
        builder.ToTable("InspectionResults", t =>
        {
            t.HasCheckConstraint("CK_InspectionResults_Scope", "[Scope] IN ('Zone', 'Row', 'Plant')");
            t.HasCheckConstraint("CK_InspectionResults_Result", "[Result] IN ('NoAbnormality', 'AbnormalityFound')");
            t.HasCheckConstraint("CHK_InspectionResult_SingleTarget",
                "([Scope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                "([Scope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                "([Scope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.InspectionDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Scope)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.TargetZoneId);
        builder.Property(x => x.TargetRowId);
        builder.Property(x => x.TargetPlantId);
        builder.Property(x => x.PlannedCareActionId);

        builder.Property(x => x.Result)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(1000);

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.TargetZoneId);
        builder.HasIndex(x => x.TargetRowId);
        builder.HasIndex(x => x.TargetPlantId);
        builder.HasIndex(x => x.PlannedCareActionId);
        builder.HasIndex(x => x.InspectionDate);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TargetZone)
            .WithMany()
            .HasForeignKey(x => x.TargetZoneId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.TargetRow)
            .WithMany()
            .HasForeignKey(x => x.TargetRowId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.TargetPlant)
            .WithMany()
            .HasForeignKey(x => x.TargetPlantId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.PlannedCareAction)
            .WithMany()
            .HasForeignKey(x => x.PlannedCareActionId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);
    }
}
