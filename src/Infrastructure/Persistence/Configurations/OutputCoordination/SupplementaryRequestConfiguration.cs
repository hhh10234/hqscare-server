using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SupplementaryRequestConfiguration : IEntityTypeConfiguration<SupplementaryRequest>
{
    public void Configure(EntityTypeBuilder<SupplementaryRequest> builder)
    {
        builder.ToTable("SupplementaryRequests");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.AdditionalQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.RequestDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DeliveryDeadline)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.ResponseInformation)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.ClosedAt);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.ContractItem)
            .WithMany(x => x.SupplementaryRequests)
            .HasForeignKey(x => x.ContractItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ContractItemId)
            .HasDatabaseName("IX_SupplementaryRequests_ContractItemId");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_SupplementaryRequests_MemberOrchardId");

        builder.HasMany(x => x.DeliveryLots)
            .WithOne(x => x.SupplementaryRequest)
            .HasForeignKey(x => x.SupplementaryRequestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
