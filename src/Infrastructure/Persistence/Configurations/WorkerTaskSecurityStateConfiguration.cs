using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerTaskSecurityStateConfiguration : IEntityTypeConfiguration<WorkerTaskSecurityState>
{
    public void Configure(EntityTypeBuilder<WorkerTaskSecurityState> builder)
    {
        builder.ToTable("WorkerTaskSecurityStates");

        builder.HasKey(x => x.CareTaskId);

        builder.Property(x => x.CareTaskId)
            .ValueGeneratedNever();

        builder.Property(x => x.InvitationGeneration)
            .IsRequired();

        builder.Property(x => x.RestoreEpoch)
            .HasMaxLength(WorkerSecurityRoot.MaxIdentifierLength)
            .IsRequired();

        builder.Property(x => x.IsClosed)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
