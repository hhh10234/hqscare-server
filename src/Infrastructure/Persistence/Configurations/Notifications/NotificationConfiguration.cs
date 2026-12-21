using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");

        builder.HasKey(x => x.Id);
        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.Property(x => x.EventType)
            .HasMaxLength(Notification.MaxEventTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.Content)
            .HasMaxLength(Notification.MaxContentLength)
            .IsRequired();

        builder.Property(x => x.IsRead)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.ReferenceRecordType)
            .HasMaxLength(Notification.MaxReferenceRecordTypeLength)
            .IsUnicode(false);

        builder.Property(x => x.ReferenceRecordId);

        builder.Property(x => x.DeduplicationKey)
            .HasMaxLength(Notification.MaxDeduplicationKeyLength)
            .IsUnicode(false);

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.HasIndex(x => x.DeduplicationKey)
            .HasDatabaseName("UQ_Notifications_DeduplicationKey")
            .IsUnique()
            .HasFilter("[DeduplicationKey] IS NOT NULL");

        builder.HasIndex(x => new { x.UserId, x.IsRead })
            .IncludeProperties(x => x.CreatedAt)
            .HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
