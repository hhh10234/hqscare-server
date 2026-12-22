using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class HarvestGradeConfiguration : IEntityTypeConfiguration<HarvestGrade>
{
    public void Configure(EntityTypeBuilder<HarvestGrade> builder)
    {
        builder.ToTable("HarvestGrades", t =>
        {
            t.HasCheckConstraint("CHK_HarvestGrades_Status", "[Status] IN ('Active', 'Retired')");
            t.HasCheckConstraint("CHK_HarvestGrades_GradeOrder", "[GradeOrder] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.VarietyId)
            .IsRequired();

        builder.Property(x => x.GradeName)
            .HasMaxLength(HarvestGrade.MaxGradeNameLength)
            .IsRequired();

        builder.Property(x => x.GradeOrder)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(HarvestGrade.MaxDescriptionLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(HarvestGradeStatus.Active)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId, x.GradeName })
            .IsUnique()
            .HasDatabaseName("UQ_HarvestGrades_Orchard_Variety_Name");

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId, x.GradeOrder })
            .HasDatabaseName("IX_HarvestGrades_MemberOrchardId_VarietyId_GradeOrder");

        builder.HasIndex(x => x.VarietyId)
            .HasDatabaseName("IX_HarvestGrades_VarietyId");

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
