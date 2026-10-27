using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PasswordResetDeliveryConfiguration : IEntityTypeConfiguration<PasswordResetDelivery>
{
    public void Configure(EntityTypeBuilder<PasswordResetDelivery> builder)
    {
        builder.ToTable("PasswordResetDeliveries");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.UserId)
            .IsRequired();

        builder.Property(d => d.Generation)
            .IsRequired();

        builder.Property(d => d.Status)
            .IsRequired();

        builder.Property(d => d.AttemptNumber)
            .IsRequired();

        builder.Property(d => d.LeaseOwner)
            .HasMaxLength(100);

        builder.Property(d => d.CreatedAt)
            .IsRequired();

        builder.Property(d => d.RowVersion)
            .IsRowVersion();

        builder.HasIndex(d => new { d.UserId, d.Generation })
            .IsUnique();

        builder.HasIndex(d => new { d.Status, d.CreatedAt })
            .HasDatabaseName("IX_PasswordResetDeliveries_ActiveJobs")
            .HasFilter("[Status] IN (0, 1)");
    }
}
