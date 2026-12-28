using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SupplyRequestItemConfiguration : IEntityTypeConfiguration<SupplyRequestItem>
{
    public void Configure(EntityTypeBuilder<SupplyRequestItem> builder)
    {
        builder.ToTable("SupplyRequestItems", table =>
        {
            table.HasCheckConstraint("CK_SupplyRequestItems_MemberPurchasePrice", "[MemberPurchasePrice] IS NULL OR [MemberPurchasePrice] >= 0");
            // AMENDMENT-v0.7 §A4: the substandard price is positive and below the member purchase price.
            table.HasCheckConstraint("CK_SupplyRequestItems_DowngradedMemberPrice",
                "[DowngradedMemberPrice] IS NULL OR ([DowngradedMemberPrice] > 0 AND ([MemberPurchasePrice] IS NULL OR [DowngradedMemberPrice] < [MemberPurchasePrice]))");
            table.HasCheckConstraint("CK_SupplyRequestItems_ServiceFee", "[ServiceFeePerUnit] >= 0");
            table.HasCheckConstraint("CK_SupplyRequestItems_TermsVersion", "[TermsVersion] >= 1");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.QuantityNeeded)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.QualityCriteria)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.ResponseDeadline)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DeliveryDeadline)
            .HasColumnType("date")
            .IsRequired();

        // GBR-124: NULL only for items created before AMENDMENT-v0.5; publishing requires a value.
        builder.Property(x => x.MemberPurchasePrice)
            .HasPrecision(18, 2);

        builder.Property(x => x.DowngradedMemberPrice)
            .HasPrecision(18, 2);

        builder.Property(x => x.ServiceFeePerUnit)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m);

        // AMENDMENT-v0.6 §1: existing rows start at version 1.
        builder.Property(x => x.TermsVersion)
            .HasDefaultValue(1)
            .IsRequired();

        builder.HasOne(x => x.OrchardSupplyRequest)
            .WithMany(x => x.SupplyRequestItems)
            .HasForeignKey(x => x.OrchardSupplyRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ContractItem)
            .WithMany(x => x.SupplyRequestItems)
            .HasForeignKey(x => x.ContractItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OrchardSupplyRequestId)
            .HasDatabaseName("IX_SupplyRequestItems_OrchardSupplyRequestId");

        builder.HasIndex(x => x.ContractItemId)
            .HasDatabaseName("IX_SupplyRequestItems_ContractItemId");

        builder.HasMany(x => x.OutputCommitments)
            .WithOne(x => x.SupplyRequestItem)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.OutputCommitments)
            .HasField("_commitments")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(x => x.ContractAllocations)
            .WithOne(x => x.SupplyRequestItem)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.ContractAllocations)
            .HasField("_allocations")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(x => x.DeliveryLots)
            .WithOne(x => x.SupplyRequestItem)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
