using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class DailyStorageIngestionLedgerConfiguration : IEntityTypeConfiguration<DailyStorageIngestionLedger>
{
    public void Configure(EntityTypeBuilder<DailyStorageIngestionLedger> builder)
    {
        builder.ToTable("DailyStorageIngestionLedgers", t =>
        {
            t.HasCheckConstraint(
                "CK_DailyStorageIngestionLedgers_NonNegative",
                "[IngestedBytes] >= 0 AND [MaxDailyIngestionBytes] > 0");
        });

        builder.HasKey(x => x.DateUtc);

        builder.Property(x => x.DateUtc)
            .HasColumnType("date");

        builder.Property(x => x.IngestedBytes)
            .IsRequired();

        builder.Property(x => x.MaxDailyIngestionBytes)
            .IsRequired();
    }
}
