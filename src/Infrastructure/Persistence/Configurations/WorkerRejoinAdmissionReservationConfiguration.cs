using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerRejoinAdmissionReservationConfiguration
    : IEntityTypeConfiguration<WorkerRejoinAdmissionReservation>
{
    public void Configure(EntityTypeBuilder<WorkerRejoinAdmissionReservation> builder)
    {
        builder.ToTable("WorkerRejoinAdmissionReservations", t =>
        {
            t.HasCheckConstraint(
                "CK_WorkerRejoinAdmissionReservations_State",
                "[State] IN ('Reserved', 'Consumed', 'Expired', 'Invalidated')");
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

        builder.Property(x => x.BootstrapSessionId)
            .IsRequired();

        builder.Property(x => x.AdmissionReceiptId)
            .HasMaxLength(WorkerPortalSession.MaxReceiptLength)
            .IsRequired();

        builder.Property(x => x.State)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.CreatedByUserId)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.ConsumedRequestId);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.CareTaskId, x.AdmissionReceiptId })
            .IsUnique()
            .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_Task_Receipt");

        builder.HasIndex(x => new { x.CareTaskId, x.InvitationGeneration, x.State, x.ExpiresAt })
            .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_Task_Gen_State_Exp");

        builder.HasIndex(x => x.BootstrapSessionId)
            .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_BootstrapSessionId");

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<WorkerPortalSession>()
            .WithMany()
            .HasForeignKey(x => x.BootstrapSessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
