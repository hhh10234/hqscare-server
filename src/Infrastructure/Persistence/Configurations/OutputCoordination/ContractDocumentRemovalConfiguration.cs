using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

// UC-088 step 4.1, GBR-156: append-only log of removed contract documents; the attachment row itself never changes.
internal sealed class ContractDocumentRemovalConfiguration : IEntityTypeConfiguration<ContractDocumentRemoval>
{
    public void Configure(EntityTypeBuilder<ContractDocumentRemoval> builder)
    {
        builder.ToTable("ContractDocumentRemovals", t =>
        {
            t.HasCheckConstraint("CK_ContractDocumentRemovals_Reason", "LEN(LTRIM(RTRIM([Reason]))) > 0");
            t.HasCheckConstraint("CK_ContractDocumentRemovals_Replacement", "[ReplacementAttachmentId] IS NULL OR [ReplacementAttachmentId] <> [AttachmentId]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Reason).HasMaxLength(ContractDocumentRemoval.MaxReasonLength).IsRequired();
        builder.HasOne<OutputContract>().WithMany().HasForeignKey(x => x.OutputContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RemovedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Attachment>().WithMany().HasForeignKey(x => x.AttachmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Attachment>().WithMany().HasForeignKey(x => x.ReplacementAttachmentId).OnDelete(DeleteBehavior.Restrict);
        // A document is removed once.
        builder.HasIndex(x => x.AttachmentId).IsUnique().HasDatabaseName("UX_ContractDocumentRemovals_Attachment");
        builder.HasIndex(x => x.ReplacementAttachmentId).IsUnique().HasFilter("[ReplacementAttachmentId] IS NOT NULL")
            .HasDatabaseName("UX_ContractDocumentRemovals_Replacement");
        builder.HasIndex(x => x.OutputContractId);
        builder.HasIndex(x => x.RemovedBy);
    }
}
