using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class Fe02NotificationJobConfiguration : IEntityTypeConfiguration<Fe02NotificationJob>
{
    public void Configure(EntityTypeBuilder<Fe02NotificationJob> builder)
    {
        builder.ToTable("Fe02NotificationJobs", table =>
        {
            table.HasCheckConstraint("CK_Fe02NotificationJobs_Status", "[Status] IN ('Pending','Processing','Completed')");
            table.HasCheckConstraint("CK_Fe02NotificationJobs_EventKind", "[EventKind] IN ('SupplyRequestPublished','DeliveryRecorded','OutputContractEnded','SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended')");
            table.HasCheckConstraint("CK_Fe02NotificationJobs_Detail",
                "([EventKind] IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended') AND [Detail] IS NOT NULL) OR ([EventKind] NOT IN ('SupplyRequestChanged','DeliveryChanged','CommitmentChanged','OutputContractAmended') AND [Detail] IS NULL)");
            table.HasCheckConstraint("CK_Fe02NotificationJobs_LeaseGeneration", "[LeaseGeneration] >= 0");
            table.HasCheckConstraint("CK_Fe02NotificationJobs_Lease", "([Status] = 'Processing' AND [LeaseOwner] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseGeneration] > 0) OR ([Status] <> 'Processing' AND [LeaseOwner] IS NULL AND [LeaseExpiresAt] IS NULL)");
        });
        builder.HasKey(x => x.EventId);
        builder.Property(x => x.EventId).ValueGeneratedNever();
        builder.Property(x => x.EventKind).HasConversion<string>().HasMaxLength(30).IsUnicode(false);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Detail).HasMaxLength(Notification.MaxContentLength);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.Status, x.LeaseExpiresAt, x.EventId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.OriginalActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
