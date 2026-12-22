using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class StagedUploadConfiguration : IEntityTypeConfiguration<StagedUpload>
{
    public void Configure(EntityTypeBuilder<StagedUpload> builder)
    {
        builder.ToTable("StagedUploads", table =>
        {
            table.HasCheckConstraint("CK_StagedUploads_Status", "[Status] IN ('Uploading','Staged','Claimed','Deleting','Deleted')");
            table.HasCheckConstraint("CK_StagedUploads_Purpose", "[Purpose] IN ('Commercial','FinalDeliveryReceipt','Amendment','BuyerShipment','SettlementPayment')");
            table.HasCheckConstraint("CK_StagedUploads_FileSize", "[FileSize] > 0 AND [FileSize] <= 10000000");
            table.HasCheckConstraint("CK_StagedUploads_Expiry", "[ExpiresAt] > [CreatedAt]");
            table.HasCheckConstraint("CK_StagedUploads_FinalTarget", "[Purpose] <> 'FinalDeliveryReceipt' OR [TargetContractId] IS NOT NULL");
            table.HasCheckConstraint("CK_StagedUploads_AmendmentTarget", "[Purpose] <> 'Amendment' OR [TargetContractId] IS NOT NULL");
            table.HasCheckConstraint("CK_StagedUploads_SettlementTarget", "[Purpose] NOT IN ('BuyerShipment','SettlementPayment') OR [TargetContractId] IS NOT NULL");
            table.HasCheckConstraint("CK_StagedUploads_Claim", "([Status] = 'Claimed' AND [AttachmentId] IS NOT NULL AND [ClaimedAt] IS NOT NULL AND [TargetContractId] IS NOT NULL) OR ([Status] <> 'Claimed' AND [AttachmentId] IS NULL AND [ClaimedAt] IS NULL)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BlobObjectKey).HasMaxLength(500).IsRequired();
        builder.Property(x => x.BlobETag).HasMaxLength(200);
        builder.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(30).IsUnicode(false);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.BlobObjectKey).IsUnique();
        builder.HasIndex(x => new { x.Status, x.ExpiresAt, x.Id });
        builder.HasIndex(x => x.AttachmentId).IsUnique().HasFilter("[AttachmentId] IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UploadedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OutputContract>().WithMany().HasForeignKey(x => x.TargetContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Attachment>().WithMany().HasForeignKey(x => x.AttachmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
