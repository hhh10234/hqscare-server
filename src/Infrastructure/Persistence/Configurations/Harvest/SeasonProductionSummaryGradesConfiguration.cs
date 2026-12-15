using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SeasonProductionSummaryGradesConfiguration : IEntityTypeConfiguration<SeasonProductionSummaryGrades>
{
    public void Configure(EntityTypeBuilder<SeasonProductionSummaryGrades> builder)
    {
        builder.ToTable("SeasonProductionSummaryGrades", t =>
        {
            t.HasCheckConstraint("CHK_SeasonProductionSummaryGrades_Quantity", "[Quantity] > 0 AND [Quantity] <= 99999999999999.9999");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.SeasonProductionSummaryId)
            .IsRequired();

        builder.Property(x => x.HarvestGradeId)
            .IsRequired();

        builder.Property(x => x.GradeName)
            .HasMaxLength(SeasonProductionSummaryGrades.MaxGradeNameLength)
            .IsRequired();

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.HasIndex(x => new { x.SeasonProductionSummaryId, x.HarvestGradeId })
            .IsUnique()
            .HasDatabaseName("UQ_SeasonProductionSummaryGrades_Summary_Grade");

        builder.HasIndex(x => x.HarvestGradeId)
            .HasDatabaseName("IX_SeasonProductionSummaryGrades_HarvestGradeId");

        builder.HasOne(x => x.SeasonProductionSummary)
            .WithMany(x => x.SummaryGrades)
            .HasForeignKey(x => x.SeasonProductionSummaryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.HarvestGrade)
            .WithMany()
            .HasForeignKey(x => x.HarvestGradeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
