using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerRejoinRequestConfiguration : IEntityTypeConfiguration<WorkerRejoinRequest>
{
    public void Configure(EntityTypeBuilder<WorkerRejoinRequest> builder)
    {
        builder.ToTable("WorkerRejoinRequests", t =>
        {
            t.HasCheckConstraint(
                "CK_WorkerRejoinRequests_SeatClass",
                "[SeatClass] IN ('Public', 'OwnerReserved')");
            t.HasCheckConstraint(
                "CK_WorkerRejoinRequests_State",
                "[State] IN ('Pending', 'Approved', 'Denied', 'Redeemed', 'Expired', 'Invalidated')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.InvitationGeneration)
            .IsRequired();

        builder.Property(x => x.RestoreEpoch)
            .HasMaxLength(WorkerPortalSession.MaxEpochLength)
            .IsRequired();

        builder.Property(x => x.RequesterBootstrapSid)
            .IsRequired();

        builder.Property(x => x.SeatClass)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ReservationId);

        builder.Property(x => x.RequestedName)
            .HasMaxLength(Worker.MaxNameLength);

        builder.Property(x => x.RequestedPhone)
            .HasMaxLength(Worker.MaxPhoneNumberLength);

        builder.Property(x => x.SelectedWorkerId);

        builder.Property(x => x.State)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.DecidedByUserId);

        builder.Property(x => x.DecidedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.EffectiveTerminalAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.PiiDeleteDueAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.PiiRedactedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.RedeemedSessionId);

        builder.Property(x => x.RecoverySessionId);

        builder.Property(x => x.IssuedRecoveryKid)
            .HasMaxLength(WorkerPortalSession.MaxKidLength)
            .IsRequired();

        builder.Property(x => x.RecoveryJti)
            .IsRequired();

        builder.Property(x => x.RecoveryExpiresAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.CareTaskId, x.InvitationGeneration, x.RequesterBootstrapSid })
            .IsUnique()
            .HasDatabaseName("IX_WorkerRejoinRequests_Task_Gen_BootstrapSid");

        builder.HasIndex(x => new { x.CareTaskId, x.InvitationGeneration, x.State, x.CreatedAt, x.Id })
            .HasDatabaseName("IX_WorkerRejoinRequests_ActiveQueue");

        builder.HasIndex(x => x.PiiDeleteDueAt)
            .HasFilter("[PiiDeleteDueAt] IS NOT NULL AND [PiiRedactedAt] IS NULL")
            .HasDatabaseName("IX_WorkerRejoinRequests_PiiRedactionDue");

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Worker>()
            .WithMany()
            .HasForeignKey(x => x.SelectedWorkerId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne<WorkerRejoinAdmissionReservation>()
            .WithMany()
            .HasForeignKey(x => x.ReservationId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
