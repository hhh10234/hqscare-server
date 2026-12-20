using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CarePlanAdjustmentConfiguration : IEntityTypeConfiguration<CarePlanAdjustment>
{
    public void Configure(EntityTypeBuilder<CarePlanAdjustment> builder)
    {
        builder.ToTable("CarePlanAdjustments", t =>
        {
            t.HasCheckConstraint("CK_CarePlanAdjustments_Reason", "LEN(TRIM([Reason])) > 0");
            t.HasCheckConstraint("CK_CarePlanAdjustments_Status", "[Status] IN ('Pending', 'Applied', 'Superseded', 'Failed')");
            t.HasCheckConstraint("CK_CarePlanAdjustments_AppliedIntegrity", "([Status] != 'Applied') OR ([AppliedAt] IS NOT NULL AND [AppliedExpectedDate] IS NOT NULL)");
            t.HasCheckConstraint("CK_CarePlanAdjustments_ActionPayload", "([NewCycleIntervalDays] IS NOT NULL AND [NewOneTimeDate] IS NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NOT NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NULL)");
            t.HasCheckConstraint(
                "CK_CarePlanAdjustments_DeviationClassification",
                "[DeviationClassification] IN ('WithinTolerance', 'MinorDeviation', 'MajorExceptionRequired')");
            t.HasCheckConstraint(
                "CK_CarePlanAdjustments_ApprovalStatus",
                "[ApprovalStatus] IN ('AutoApproved', 'PendingExceptionReview', 'ApprovedException', 'Rejected')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SeasonalCarePlanId)
            .IsRequired();

        builder.Property(x => x.CareActionId)
            .IsRequired();

        builder.Property(x => x.TargetCropSeasonStageId)
            .IsRequired();

        builder.Property(x => x.OriginalRule)
            .IsRequired();

        builder.Property(x => x.AdjustedRule)
            .IsRequired();

        builder.Property(x => x.Reason)
            .HasMaxLength(CarePlanAdjustment.MaxReasonLength)
            .IsRequired();

        builder.Property(x => x.EffectiveDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.NewCycleIntervalDays)
            .IsRequired(false);

        builder.Property(x => x.NewOneTimeDate)
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.LastTaskVerifiedDate)
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(CarePlanAdjustmentStatus.Pending)
            .IsRequired();

        builder.Property(x => x.AppliedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired(false);

        builder.Property(x => x.AppliedExpectedDate)
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.AnchorVerifiedDate)
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.FailureCount)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.NextAttemptAt)
            .HasColumnType("datetimeoffset")
            .IsRequired(false);

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(CarePlanAdjustment.MaxErrorMessageLength)
            .IsRequired(false);

        builder.Property(x => x.BaselineRuleSnapshot)
            .HasDefaultValue("{}")
            .IsRequired();

        builder.Property(x => x.DeviationClassification)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .HasDefaultValue(CarePlanDeviationClassification.WithinTolerance)
            .IsRequired();

        builder.Property(x => x.ApprovalStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .HasDefaultValue(CarePlanAdjustmentApprovalStatus.AutoApproved)
            .IsRequired();

        builder.Property(x => x.ReviewedByUserId)
            .IsRequired(false);

        builder.Property(x => x.ReviewerCredentialRef)
            .HasMaxLength(CarePlanAdjustment.MaxReviewerCredentialRefLength)
            .IsRequired(false);

        builder.Property(x => x.ReviewedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired(false);

        builder.Property(x => x.ReviewDecisionNote)
            .HasMaxLength(CarePlanAdjustment.MaxReviewDecisionNoteLength)
            .IsRequired(false);

        builder.Property<DateTimeOffset>("CreatedAt")
            .HasColumnType("datetimeoffset")
            .HasDefaultValueSql("SYSDATETIMEOFFSET()")
            .IsRequired();

        builder.HasIndex(x => x.SeasonalCarePlanId);
        builder.HasIndex(x => x.CareActionId);
        builder.HasIndex(x => x.EffectiveDate);
        builder.HasIndex(x => x.TargetCropSeasonStageId);
        builder.HasIndex(x => x.ReviewedByUserId);
        builder.HasIndex(x => new { x.TargetCropSeasonStageId, x.CareActionId, x.EffectiveDate })
            .HasDatabaseName("IX_CarePlanAdjustments_Target_Pending")
            .HasFilter("[Status] = 'Pending'");

        builder.HasOne(x => x.SeasonalCarePlan)
            .WithMany(x => x.Adjustments)
            .HasForeignKey(x => x.SeasonalCarePlanId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CareAction)
            .WithMany()
            .HasForeignKey(x => x.CareActionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CropSeasonStage>()
            .WithMany()
            .HasForeignKey(x => x.TargetCropSeasonStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReviewedByUser)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
