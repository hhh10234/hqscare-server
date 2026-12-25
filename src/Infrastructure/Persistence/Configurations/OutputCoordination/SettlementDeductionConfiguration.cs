using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SettlementDeductionConfiguration : IEntityTypeConfiguration<SettlementDeduction>
{
    public void Configure(EntityTypeBuilder<SettlementDeduction> builder)
    {
        builder.ToTable("SettlementDeductions", t => t.HasCheckConstraint("CK_SettlementDeductions_Kind", "[Kind] IN ('InputAdvance','ServiceFee','Other')"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        // GBR-150: an input handover line is deducted at most once across all active statements.
        builder.HasIndex(x => x.ClaimedInputHandoverLineId).IsUnique().HasFilter("[ClaimedInputHandoverLineId] IS NOT NULL")
            .HasDatabaseName("UX_SettlementDeductions_ClaimedHandoverLine");
        builder.HasOne<InputHandoverLine>().WithMany().HasForeignKey(x => x.InputHandoverLineId).OnDelete(DeleteBehavior.Restrict);
    }
}
