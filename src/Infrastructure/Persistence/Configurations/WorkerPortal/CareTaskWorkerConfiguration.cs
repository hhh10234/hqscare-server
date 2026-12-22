using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskWorkerConfiguration : IEntityTypeConfiguration<CareTaskWorker>
{
    public void Configure(EntityTypeBuilder<CareTaskWorker> builder)
    {
        builder.ToTable("CareTaskWorkers");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.WorkerId)
            .IsRequired();

        builder.Property(x => x.JoinedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.CompletedAt)
            .HasColumnType("datetimeoffset");

        builder.HasIndex(x => x.WorkerId);

        builder.HasIndex(x => new { x.CareTaskId, x.WorkerId })
            .IsUnique()
            .HasDatabaseName("UQ_CareTaskWorker");

        builder.HasOne(x => x.Worker)
            .WithMany()
            .HasForeignKey(x => x.WorkerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
