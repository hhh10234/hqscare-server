using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class TaskPhotoUploadReservationConfiguration : IEntityTypeConfiguration<TaskPhotoUploadReservation>
{
    public void Configure(EntityTypeBuilder<TaskPhotoUploadReservation> builder)
    {
        builder.ToTable("TaskPhotoUploadReservations", t =>
        {
            t.HasCheckConstraint("CK_TaskPhotoUploadReservations_Status", "[Status] IN (0, 1, 2, 3, 4, 5, 6)");
            t.HasCheckConstraint("CK_TaskPhotoUploadReservations_ChargeState", "[ChargeState] IN (0, 1, 2)");
            t.HasCheckConstraint("CK_TaskPhotoUploadReservations_ActorType", "[ActorType] IN ('User', 'WorkerToken', 'BackgroundJob')");
            t.HasCheckConstraint("CK_TaskPhotoUploadReservations_ReservedBytes", "[ReservedBytes] > 0");
            t.HasCheckConstraint("CK_TaskPhotoUploadReservations_FileSize", "[FileSize] IS NULL OR [FileSize] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.TaskId)
            .IsRequired();

        builder.Property(x => x.CurrentUserOwnerId)
            .IsRequired();

        builder.Property(x => x.ActorType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(ActorType.User)
            .IsRequired();

        builder.Property(x => x.WorkerSessionId);

        builder.Property(x => x.InvitationGeneration);

        builder.Property(x => x.IdempotencyKey)
            .HasMaxLength(TaskPhotoUploadReservation.MaxIdempotencyKeyLength)
            .IsUnicode(false);

        builder.Property(x => x.PayloadHash)
            .HasMaxLength(TaskPhotoUploadReservation.MaxPayloadHashLength)
            .IsUnicode(false);

        builder.Property(x => x.Status)
            .IsRequired();

        builder.Property(x => x.ChargeState)
            .IsRequired();

        builder.Property(x => x.AttachmentId);

        builder.Property(x => x.StorageKey)
            .HasMaxLength(TaskPhotoUploadReservation.MaxStorageKeyLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.ReservedBytes)
            .IsRequired();

        builder.Property(x => x.FileSize);

        builder.Property(x => x.AttemptKey)
            .IsRequired();

        builder.Property(x => x.LeaseToken)
            .IsRequired();

        builder.Property(x => x.ReservedAt)
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .IsRequired();

        builder.Property(x => x.PurgeClaimedAt);

        builder.Property(x => x.PurgeClaimToken);

        builder.Property(x => x.PurgeCompletedAt);

        builder.Property(x => x.ReferencedAt);

        builder.Property(x => x.RequiresManualReconciliation)
            .HasDefaultValue(false)
            .IsRequired();

        builder.HasIndex(x => x.AttachmentId)
            .HasDatabaseName("IX_TaskPhotoUploadReservations_AttachmentId");

        builder.HasIndex(x => new { x.TaskId, x.AttemptKey })
            .IsUnique()
            .HasDatabaseName("UX_TaskPhotoUploadReservations_TaskId_AttemptKey");

        builder.HasIndex(x => new { x.TaskId, x.ActorType, x.CurrentUserOwnerId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL AND [WorkerSessionId] IS NULL")
            .HasDatabaseName("UX_TaskPhotoUploadReservations_TaskId_Owner_IdempotencyKey");

        builder.HasIndex(x => new { x.TaskId, x.ActorType, x.WorkerSessionId, x.InvitationGeneration, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL AND [WorkerSessionId] IS NOT NULL")
            .HasDatabaseName("UX_TaskPhotoUploadReservations_Worker_IdempotencyKey");

        builder.HasIndex(x => new { x.TaskId, x.Status })
            .HasDatabaseName("IX_TaskPhotoUploadReservations_TaskId_Status");
    }
}
