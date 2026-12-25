using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class RevenueTransactionConfiguration : IEntityTypeConfiguration<RevenueTransaction>
{
    public void Configure(EntityTypeBuilder<RevenueTransaction> builder)
    {
        builder.ToTable("RevenueTransactions", t =>
        {
            t.HasCheckConstraint("CHK_RevenueTransactions_Source", "[Source] IN ('CooperativeContract', 'DirectWholesale', 'Retail', 'Other')");
            t.HasCheckConstraint("CHK_RevenueTransactions_Amount", "[Amount] > 0 OR ([Source] = 'CooperativeContract' AND [Amount] <> 0)");
            t.HasCheckConstraint("CHK_RevenueTransactions_Quantity", "[Quantity] IS NULL OR [Quantity] > 0");
            t.HasCheckConstraint("CHK_RevenueTransactions_UnitPrice", "[UnitPrice] IS NULL OR [UnitPrice] > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CropSeasonId)
            .IsRequired();

        builder.Property(x => x.ZoneId)
            .IsRequired();

        builder.Property(x => x.Source)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.HarvestGradeId);

        builder.Property(x => x.UnitPrice)
            .HasPrecision(18, 2);

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.TransactionDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Reference)
            .HasMaxLength(RevenueTransaction.MaxReferenceLength);

        builder.Property(x => x.Note)
            .HasMaxLength(RevenueTransaction.MaxNoteLength);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.CropSeasonId)
            .HasDatabaseName("IX_RevenueTransactions_CropSeasonId");

        builder.HasIndex(x => x.ZoneId)
            .HasDatabaseName("IX_RevenueTransactions_ZoneId");

        builder.HasIndex(x => x.HarvestGradeId)
            .HasDatabaseName("IX_RevenueTransactions_HarvestGradeId");

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Zone)
            .WithMany()
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.HarvestGrade)
            .WithMany()
            .HasForeignKey(x => x.HarvestGradeId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
