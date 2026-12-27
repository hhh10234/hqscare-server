using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SettlementStatementConfiguration : IEntityTypeConfiguration<SettlementStatement>
{
    public void Configure(EntityTypeBuilder<SettlementStatement> builder)
    {
        // AMENDMENT-v0.9 §5 (UC-097 to UC-099).
        builder.ToTable("SettlementStatements", t =>
        {
            t.HasCheckConstraint("CK_SettlementStatements_Status", "[Status] IN ('Draft','Issued','Confirmed','Disputed','Paid','Cancelled')");
            t.HasCheckConstraint("CK_SettlementStatements_Kind", "[Kind] IN ('Original','Adjustment')");
            t.HasCheckConstraint("CK_SettlementStatements_Number", "[Status] = 'Draft' OR ([StatementNumber] IS NOT NULL AND [IssuedAt] IS NOT NULL)");
            t.HasCheckConstraint("CK_SettlementStatements_Payable", "[PayableAmount] >= 0 AND [OutstandingBalance] >= 0");
            t.HasCheckConstraint("CK_SettlementStatements_Payment",
                "[Status] <> 'Paid' OR ([PaymentDate] IS NOT NULL AND [PaymentMethod] IS NOT NULL AND [PaymentReference] IS NOT NULL)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.StatementNumber).HasMaxLength(60);
        builder.Property(x => x.SaleAmount).HasPrecision(18, 2);
        builder.Property(x => x.DeductionAmount).HasPrecision(18, 2);
        builder.Property(x => x.PayableAmount).HasPrecision(18, 2);
        builder.Property(x => x.OutstandingBalance).HasPrecision(18, 2);
        builder.Property(x => x.DisputeReason).HasMaxLength(SettlementStatement.MaxReasonLength);
        builder.Property(x => x.CancellationReason).HasMaxLength(SettlementStatement.MaxReasonLength);
        builder.Property(x => x.PaymentReference).HasMaxLength(SettlementStatement.MaxReferenceLength);
        builder.HasIndex(x => x.StatementNumber).IsUnique().HasFilter("[StatementNumber] IS NOT NULL").HasDatabaseName("UX_SettlementStatements_Number");
        // At most one draft per orchard and contract; the application keeps at most one unpaid statement as well.
        builder.HasIndex(x => new { x.OutputContractId, x.MemberOrchardId }).IsUnique().HasFilter("[Status] = 'Draft'")
            .HasDatabaseName("UX_SettlementStatements_Draft");
        builder.HasOne(x => x.OutputContract).WithMany().HasForeignKey(x => x.OutputContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.MemberOrchard).WithMany().HasForeignKey(x => x.MemberOrchardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SettlementStatementId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Deductions).WithOne().HasForeignKey(x => x.SettlementStatementId).OnDelete(DeleteBehavior.Cascade);
    }
}
