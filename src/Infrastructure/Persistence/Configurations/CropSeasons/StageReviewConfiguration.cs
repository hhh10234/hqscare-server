using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class StageReviewConfiguration : IEntityTypeConfiguration<StageReview>
{
    public void Configure(EntityTypeBuilder<StageReview> builder)
    {
        builder.ToTable("StageReviews", t =>
        {
            t.HasCheckConstraint("CK_StageReviews_Decision", "[Decision] IN ('Transition', 'Keep')");
            t.HasCheckConstraint("CK_StageReviews_Observations", "LEN(TRIM([FieldObservations])) > 0");
            t.HasCheckConstraint("CK_StageReviews_KeepRule", "([Decision] = 'Keep' AND [Reason] IS NOT NULL AND LEN(TRIM([Reason])) > 0 AND [NextReviewDate] IS NOT NULL AND [NextReviewDate] > [ReviewDate]) OR ([Decision] = 'Transition')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CropSeasonStageId)
            .IsRequired();

        builder.Property(x => x.ReviewDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.FieldObservations)
            .HasMaxLength(StageReview.MaxObservationsLength)
            .IsRequired();

        builder.Property(x => x.Decision)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.Reason)
            .HasMaxLength(StageReview.MaxReasonLength);

        builder.Property(x => x.NextReviewDate)
            .HasColumnType("date");

        builder.HasIndex(x => x.CropSeasonStageId);
        builder.HasIndex(x => x.ReviewDate);

        builder.HasOne(x => x.CropSeasonStage)
            .WithMany(x => x.Reviews)
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
