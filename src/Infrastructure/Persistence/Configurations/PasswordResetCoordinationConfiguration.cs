using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PasswordResetCoordinationConfiguration : IEntityTypeConfiguration<PasswordResetCoordination>
{
    public void Configure(EntityTypeBuilder<PasswordResetCoordination> builder)
    {
        builder.ToTable("PasswordResetCoordinations");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .ValueGeneratedNever();

        builder.Property(c => c.UserId)
            .IsRequired();

        builder.HasIndex(c => c.UserId)
            .IsUnique();

        builder.Property(c => c.LatestCommittedGeneration)
            .IsRequired();

        builder.Property(c => c.RowVersion)
            .IsRowVersion();
    }
}
