using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class WorkerSecurityRootConfiguration : IEntityTypeConfiguration<WorkerSecurityRoot>
{
    public void Configure(EntityTypeBuilder<WorkerSecurityRoot> builder)
    {
        builder.ToTable("WorkerSecurityRoots");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.DeploymentId)
            .HasMaxLength(WorkerSecurityRoot.MaxIdentifierLength)
            .IsRequired();

        builder.Property(x => x.RestoreEpoch)
            .HasMaxLength(WorkerSecurityRoot.MaxIdentifierLength)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.HasData(new
        {
            Id = (byte)1,
            DeploymentId = "default",
            RestoreEpoch = "epoch-1",
            UpdatedAt = new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero),
        });
    }
}
