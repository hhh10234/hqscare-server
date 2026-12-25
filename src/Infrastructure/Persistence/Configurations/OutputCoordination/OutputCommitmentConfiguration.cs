using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class OutputCommitmentConfiguration : IEntityTypeConfiguration<OutputCommitment>
{
    public void Configure(EntityTypeBuilder<OutputCommitment> builder)
    {
        builder.ToTable("OutputCommitments", table =>
            table.HasCheckConstraint("CK_OutputCommitments_AcceptedTermsVersion", "[AcceptedTermsVersion] >= 1"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.DeletedAt).HasColumnType("datetimeoffset");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CommittedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.CommitmentDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.CommittedAt)
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        // AMENDMENT-v0.6 §2: accepted terms version and snapshot (GBR-131, GBR-132).
        builder.Property(x => x.AcceptedTermsVersion)
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(x => x.AcceptedQualityCriteria)
            .HasMaxLength(1000);

        builder.Property(x => x.AcceptedMemberPurchasePrice)
            .HasPrecision(18, 2);

        builder.Property(x => x.AcceptedServiceFeePerUnit)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m);

        builder.Property(x => x.ReconfirmationReminderCount)
            .HasDefaultValue(0);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SupplyRequestItem)
            .WithMany(x => x.OutputCommitments)
            .HasForeignKey(x => x.SupplyRequestItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MemberOrchardId, x.SupplyRequestItemId })
            .IsUnique()
            .HasFilter("[DeletedAt] IS NULL")
            .HasDatabaseName("UX_OutputCommitments_ActivePair");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_OutputCommitments_MemberOrchardId");

        builder.HasIndex(x => x.SupplyRequestItemId)
            .HasDatabaseName("IX_OutputCommitments_SupplyRequestItemId");
    }
}
