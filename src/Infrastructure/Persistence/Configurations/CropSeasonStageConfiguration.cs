using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CropSeasonStageConfiguration : IEntityTypeConfiguration<CropSeasonStage>
{
    public void Configure(EntityTypeBuilder<CropSeasonStage> builder)
    {
        builder.ToTable("CropSeasonStages", t =>
        {
            t.HasCheckConstraint("CK_CropSeasonStages_Status", "[Status] IN ('NotStarted', 'Active', 'Closed')");
            t.HasCheckConstraint("CK_CropSeasonStages_StageOrder", "[StageOrder] > 0");
            t.HasCheckConstraint("CK_CropSeasonStages_Dates", "([StartDate] IS NULL AND [EndDate] IS NULL) OR ([StartDate] IS NOT NULL AND ([EndDate] IS NULL OR [EndDate] >= [StartDate]))");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CropSeasonId)
            .IsRequired();

        builder.Property(x => x.SeasonalStageId)
            .IsRequired();

        builder.Property(x => x.StageOrder)
            .IsRequired();

        builder.Property(x => x.StageName)
            .HasMaxLength(CropSeasonStage.MaxStageNameLength)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(CropSeasonStageStatus.NotStarted)
            .IsRequired();

        builder.Property(x => x.ExpectedReviewDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.StartDate)
            .HasColumnType("date");

        builder.Property(x => x.EndDate)
            .HasColumnType("date");

        builder.HasIndex(x => x.CropSeasonId)
            .IsUnique()
            .HasFilter("[Status] = 'Active'")
            .HasDatabaseName("UQ_ActiveStage_Per_Season");

        builder.HasIndex(x => x.CropSeasonId);
        builder.HasIndex(x => x.SeasonalStageId);
        builder.HasIndex(x => new { x.CropSeasonId, x.StageOrder })
            .IsUnique()
            .HasDatabaseName("IX_CropSeasonStages_CropSeasonId_StageOrder");
        builder.HasIndex(x => x.ExpectedReviewDate);

        builder.HasOne(x => x.CropSeason)
            .WithMany(x => x.Stages)
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.SeasonalStage)
            .WithMany()
            .HasForeignKey(x => x.SeasonalStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.ExpectedCares)
            .WithOne(x => x.CropSeasonStage)
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Reviews)
            .WithOne(x => x.CropSeasonStage)
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
