using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class StorageVolumeAccountingConfiguration : IEntityTypeConfiguration<StorageVolumeAccounting>
{
    public void Configure(EntityTypeBuilder<StorageVolumeAccounting> builder)
    {
        builder.ToTable("StorageVolumeAccountings", t =>
        {
            t.HasCheckConstraint("CK_StorageVolumeAccountings_Singleton", "[Id] = 1");
            t.HasCheckConstraint(
                "CK_StorageVolumeAccountings_NonNegative",
                "[TotalAllocatedBytes] >= 0 AND [OutstandingWriterLiabilityBytes] >= 0 AND [MaxVolumeBytes] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.TotalAllocatedBytes)
            .IsRequired();

        builder.Property(x => x.OutstandingWriterLiabilityBytes)
            .IsRequired();

        builder.Property(x => x.MaxVolumeBytes)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion()
            .IsRequired();

        builder.Property(x => x.LastPhysicalBytesObserved);

        builder.Property(x => x.LastObservedMetricTimestamp);

        builder.Property(x => x.LastTelemetryPolledAt);
    }
}
