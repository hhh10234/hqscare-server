using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

// UC-088, GBR-122: append-only amendment log of an output contract.
internal sealed class ContractAmendmentConfiguration : IEntityTypeConfiguration<ContractAmendment>
{
    public void Configure(EntityTypeBuilder<ContractAmendment> builder)
    {
        builder.ToTable("ContractAmendments", table =>
            table.HasCheckConstraint("CK_ContractAmendments_Reason", "LEN(LTRIM(RTRIM([Reason]))) > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Reason).HasMaxLength(ContractAmendment.MaxReasonLength).IsRequired();
        builder.Property(x => x.PreviousValues).IsRequired();
        builder.Property(x => x.NewValues).IsRequired();
        builder.HasOne<OutputContract>().WithMany().HasForeignKey(x => x.OutputContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Attachment>().WithMany().HasForeignKey(x => x.AppendixAttachmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.OutputContractId, x.OccurredAt, x.Id });
        builder.HasIndex(x => x.ActorId);
        builder.HasIndex(x => x.AppendixAttachmentId).IsUnique().HasFilter("[AppendixAttachmentId] IS NOT NULL");
    }
}
