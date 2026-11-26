using HQSCare.Domain.Entities;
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
