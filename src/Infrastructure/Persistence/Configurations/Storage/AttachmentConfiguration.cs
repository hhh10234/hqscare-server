using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("Attachments", t =>
        {
            t.HasCheckConstraint("CK_Attachments_FileType", "[FileType] IN ('Photo', 'Document')");
            t.HasCheckConstraint("CK_Attachments_DocumentKind", "[DocumentKind] IN ('PurchaseDocument', 'ContractDocument', 'FinalDeliveryReceipt', 'CompletionPhoto', 'FindingPhoto', 'RevenueBill', 'ContractAmendment', 'BuyerShipmentDocument', 'SettlementPaymentReceipt')");
            t.HasCheckConstraint("CK_Attachments_ActorType", "[ActorType] IN ('User', 'WorkerToken', 'BackgroundJob')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.EntityType)
            .HasMaxLength(Attachment.MaxEntityTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.EntityId)
            .IsRequired();

        builder.Property(x => x.FileType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.DocumentKind)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.FileUrl)
            .HasMaxLength(Attachment.MaxFileUrlLength)
            .IsRequired();

        builder.Property(x => x.FileName)
            .HasMaxLength(Attachment.MaxFileNameLength)
            .IsRequired();

        builder.Property(x => x.ContentType)
            .HasMaxLength(Attachment.MaxContentTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.FileSize)
            .IsRequired();

        builder.Property(x => x.UploadedBy);

        builder.Property(x => x.ActorType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(ActorType.User)
            .IsRequired();

        builder.Property(x => x.UploadedAt)
            .IsRequired();

        builder.HasIndex(x => new { x.EntityType, x.EntityId });

        builder.HasOne(x => x.Uploader)
            .WithMany()
            .HasForeignKey(x => x.UploadedBy)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
