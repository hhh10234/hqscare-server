using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerPortalSessionConfiguration : IEntityTypeConfiguration<WorkerPortalSession>
{
    public void Configure(EntityTypeBuilder<WorkerPortalSession> builder)
    {
        builder.ToTable("WorkerPortalSessions", t =>
        {
            t.HasCheckConstraint(
                "CK_WorkerPortalSessions_Purpose",
                "[Purpose] IN ('WorkerJoin', 'WorkerRecovery', 'WorkerTask')");
            t.HasCheckConstraint(
                "CK_WorkerPortalSessions_State",
                "[State] IN ('Active', 'Consumed', 'Revoked', 'Expired', 'Invalidated')");
            t.HasCheckConstraint(
                "CK_WorkerPortalSessions_AttemptMode",
                "[AttemptMode] IS NULL OR [AttemptMode] IN ('Join', 'ExplicitRejoin')");
            t.HasCheckConstraint(
                "CK_WorkerPortalSessions_OutcomeKind",
                "[OutcomeKind] IS NULL OR [OutcomeKind] IN ('SessionCommitted', 'RecoveryPending')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.WorkerId);

        builder.Property(x => x.CareTaskWorkerId);

        builder.Property(x => x.Purpose)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.InvitationGeneration)
            .IsRequired();

        builder.Property(x => x.RestoreEpoch)
            .HasMaxLength(WorkerPortalSession.MaxEpochLength)
            .IsRequired();

        builder.Property(x => x.State)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.AttemptMode)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.CanonicalName)
            .HasMaxLength(Worker.MaxNameLength);

        builder.Property(x => x.CanonicalPhoneNumber)
            .HasMaxLength(Worker.MaxPhoneNumberLength);

        builder.Property(x => x.IntentRedactedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.AdmissionReceiptId)
            .HasMaxLength(WorkerPortalSession.MaxReceiptLength);

        builder.Property(x => x.IssuedKid)
            .HasMaxLength(WorkerPortalSession.MaxKidLength)
            .IsRequired();

        builder.Property(x => x.Jti)
            .IsRequired();

        builder.Property(x => x.IssuedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.NotBeforeAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.ConsumedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.OutcomeKind)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.OutcomeTargetId);

        builder.Property(x => x.RevokedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.RevocationReason)
            .HasMaxLength(WorkerPortalSession.MaxRevocationReasonLength);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.AdmissionReceiptId)
            .IsUnique()
            .HasFilter("[AdmissionReceiptId] IS NOT NULL")
            .HasDatabaseName("IX_WorkerPortalSessions_AdmissionReceiptId");

        builder.HasIndex(x => new { x.CareTaskId, x.InvitationGeneration, x.State })
            .HasDatabaseName("IX_WorkerPortalSessions_Task_Gen_State");

        builder.HasIndex(x => new { x.CareTaskId, x.WorkerId, x.Purpose, x.State })
            .HasDatabaseName("IX_WorkerPortalSessions_Task_Worker_Purpose_State");

        builder.HasIndex(x => new { x.Purpose, x.ExpiresAt })
            .HasFilter("[IntentRedactedAt] IS NULL AND [CanonicalName] IS NOT NULL")
            .HasDatabaseName("IX_WorkerPortalSessions_JoinIntentRedactionDue");

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Worker>()
            .WithMany()
            .HasForeignKey(x => x.WorkerId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
