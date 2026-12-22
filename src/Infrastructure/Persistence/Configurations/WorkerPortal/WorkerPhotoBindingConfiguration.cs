using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerPhotoBindingConfiguration : IEntityTypeConfiguration<WorkerPhotoBinding>
{
    public void Configure(EntityTypeBuilder<WorkerPhotoBinding> builder)
    {
        builder.ToTable("WorkerPhotoBindings", t =>
        {
            t.HasCheckConstraint("CK_WorkerPhotoBindings_InvitationGeneration", "[InvitationGeneration] > 0");
        });

        builder.HasKey(x => x.AttachmentId);

        builder.Property(x => x.AttachmentId)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.WorkerId)
            .IsRequired();

        builder.Property(x => x.WorkerSessionId)
            .IsRequired();

        builder.Property(x => x.InvitationGeneration)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.HasIndex(x => new { x.CareTaskId, x.WorkerSessionId, x.InvitationGeneration })
            .HasDatabaseName("IX_WorkerPhotoBindings_Task_Session_Gen");

        builder.HasIndex(x => x.WorkerId)
            .HasDatabaseName("IX_WorkerPhotoBindings_WorkerId");

        builder.HasOne<Attachment>()
            .WithOne()
            .HasForeignKey<WorkerPhotoBinding>(x => x.AttachmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Worker>()
            .WithMany()
            .HasForeignKey(x => x.WorkerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<WorkerPortalSession>()
            .WithMany()
            .HasForeignKey(x => x.WorkerSessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
