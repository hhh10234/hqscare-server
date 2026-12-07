using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PhiEvidenceRevisionConfiguration : IEntityTypeConfiguration<PhiEvidenceRevision>
{
    public void Configure(EntityTypeBuilder<PhiEvidenceRevision> builder)
    {
        builder.ToTable("PhiEvidenceRevisions", table =>
        {
            table.HasCheckConstraint("CK_PhiEvidenceRevisions_VersionAndDates",
                "[Version] > 0 AND ([EndDate] IS NULL OR [EndDate] >= [Date])");
            table.HasCheckConstraint("CK_PhiEvidenceRevisions_Review",
                """
                ([Status] = 1 AND [ReviewedBy] IS NULL AND [ReviewedAt] IS NULL AND [ReviewReason] IS NULL)
                OR ([Status] IN (2, 3) AND [ReviewedBy] IS NOT NULL AND [ReviewedBy] <> [SubmittedBy]
                    AND [ReviewedAt] >= [SubmittedAt] AND [ReviewedAt] IS NOT NULL AND [ReviewReason] IS NOT NULL)
                """);
            table.HasCheckConstraint("CK_PhiEvidenceRevisions_Intervals",
                """
                ([PreHarvestIntervalDays] IS NULL OR [PreHarvestIntervalDays] BETWEEN 0 AND 3650)
                AND ([ReEntryIntervalHours] IS NULL OR [ReEntryIntervalHours] BETWEEN 0 AND 3650)
                """);
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Date).HasColumnType("date");
        builder.Property(x => x.EndDate).HasColumnType("date");
        builder.Property(x => x.SourceReference).HasMaxLength(PhiEvidenceRevision.MaxSourceReferenceLength);
        builder.Property(x => x.SourceContent).HasMaxLength(PhiEvidenceRevision.MaxSourceContentLength);
        builder.Property(x => x.Reason).HasMaxLength(PhiEvidenceRevision.MaxReasonLength);
        builder.Property(x => x.RegistrationCode).HasMaxLength(InputProduct.MaxRegistrationCodeLength);
        builder.Property(x => x.RegistrationVersion).HasMaxLength(PhiEvidenceRevision.MaxRegistrationVersionLength);
        builder.Property(x => x.ApplicationUse).HasMaxLength(PhiEvidenceRevision.MaxUseLength);
        builder.Property(x => x.ApplicationMethod).HasMaxLength(PhiEvidenceRevision.MaxMethodLength);
        builder.Property(x => x.Dose).HasPrecision(12, 4);
        builder.Property(x => x.MinimumDose).HasPrecision(12, 4);
        builder.Property(x => x.MaximumDose).HasPrecision(12, 4);
        builder.Property(x => x.DoseUnit).HasMaxLength(PhiEvidenceRevision.MaxDoseUnitLength);
        builder.Property(x => x.ReviewReason).HasMaxLength(PhiEvidenceRevision.MaxReasonLength);
        builder.HasIndex(x => new { x.DocumentId, x.Version }).IsUnique();
        builder.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PhiEvidenceRevision>().WithMany().HasForeignKey(x => x.LabelEvidenceRevisionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.SubmittedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);

        foreach (var property in builder.Metadata.GetProperties().Where(property => property.Name is not
            (nameof(PhiEvidenceRevision.Status) or nameof(PhiEvidenceRevision.ReviewedBy) or nameof(PhiEvidenceRevision.ReviewedAt)
            or nameof(PhiEvidenceRevision.ReviewReason))))
        {
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        }
    }
}
