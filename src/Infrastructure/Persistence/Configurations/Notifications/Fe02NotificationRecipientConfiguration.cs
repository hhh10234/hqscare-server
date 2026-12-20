using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class Fe02NotificationRecipientConfiguration : IEntityTypeConfiguration<Fe02NotificationRecipient>
{
    public void Configure(EntityTypeBuilder<Fe02NotificationRecipient> builder)
    {
        builder.ToTable("Fe02NotificationRecipients", table =>
        {
            table.HasCheckConstraint("CK_Fe02NotificationRecipients_Status", "[Status] IN ('Pending','Delivered','Skipped')");
            table.HasCheckConstraint("CK_Fe02NotificationRecipients_Outcome", "([Status] = 'Pending' AND [NotificationId] IS NULL AND [ProcessedAt] IS NULL) OR ([Status] = 'Delivered' AND [NotificationId] IS NOT NULL AND [ProcessedAt] IS NOT NULL) OR ([Status] = 'Skipped' AND [NotificationId] IS NULL AND [ProcessedAt] IS NOT NULL)");
        });
        builder.HasKey(x => new { x.EventId, x.RecipientId });
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(x => new { x.EventId, x.Status, x.RecipientId });
        builder.HasIndex(x => x.NotificationId).IsUnique().HasFilter("[NotificationId] IS NOT NULL");
        builder.HasOne<Fe02NotificationJob>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Notification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Restrict);
    }
}
