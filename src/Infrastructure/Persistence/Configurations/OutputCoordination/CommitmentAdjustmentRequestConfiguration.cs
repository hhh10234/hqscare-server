using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CommitmentAdjustmentRequestConfiguration : IEntityTypeConfiguration<CommitmentAdjustmentRequest>
{
    public void Configure(EntityTypeBuilder<CommitmentAdjustmentRequest> builder)
    {
        builder.ToTable("CommitmentAdjustmentRequests", t =>
        {
            t.HasCheckConstraint("CK_CommitmentAdjustmentRequests_Status", "[Status] IN (1,2,3,4)");
            t.HasCheckConstraint("CK_CommitmentAdjustmentRequests_Quantity", "[RequestedQuantity] >= 0 AND [RequestedQuantity] < [PreviousQuantity]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.PreviousQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.RequestedQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.DecisionNote).HasMaxLength(500);
        builder.HasOne(x => x.OutputCommitment)
            .WithMany()
            .HasForeignKey(x => x.OutputCommitmentId)
            .OnDelete(DeleteBehavior.Restrict);
        // F6: at most one pending request per commitment.
        builder.HasIndex(x => x.OutputCommitmentId)
            .IsUnique()
            .HasFilter("[Status] = 1")
            .HasDatabaseName("UX_CommitmentAdjustmentRequests_Pending");
        builder.HasIndex(x => new { x.OutputCommitmentId, x.CreatedAt })
            .HasDatabaseName("IX_CommitmentAdjustmentRequests_Commitment");
    }
}
