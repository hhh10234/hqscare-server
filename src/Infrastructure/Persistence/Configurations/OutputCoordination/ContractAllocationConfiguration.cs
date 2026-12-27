using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ContractAllocationConfiguration : IEntityTypeConfiguration<ContractAllocation>
{
    public void Configure(EntityTypeBuilder<ContractAllocation> builder)
    {
        builder.ToTable("ContractAllocations");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.AllocatedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.AcceptedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        // AMENDMENT-v0.8 B2/B3: the orchard's answer; legacy rows are Accepted.
        builder.Property(x => x.ResponseStatus)
            .HasConversion<int>()
            .HasDefaultValue(OfferResponseStatus.Accepted)
            .HasSentinel((OfferResponseStatus)0)
            .IsRequired();

        builder.Property(x => x.ResponseDeadline)
            .HasColumnType("date");

        builder.Property(x => x.DeclineReason)
            .HasMaxLength(500);

        builder.Property(x => x.ReminderCount)
            .HasDefaultValue(0);

        builder.ToTable(t => t.HasCheckConstraint("CK_ContractAllocations_ResponseStatus", "[ResponseStatus] IN (1,2,3)"));

        builder.Property(x => x.AllocationDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SupplyRequestItem)
            .WithMany(x => x.ContractAllocations)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MemberOrchardId, x.SupplyRequestItemId })
            .IsUnique()
            .HasDatabaseName("UX_ContractAllocations_MemberOrchardId_SupplyRequestItemId");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_ContractAllocations_MemberOrchardId");

        builder.HasIndex(x => x.SupplyRequestItemId)
            .HasDatabaseName("IX_ContractAllocations_SupplyRequestItemId");
    }
}
