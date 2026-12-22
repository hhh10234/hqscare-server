using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class OperationalExpenseConfiguration : IEntityTypeConfiguration<OperationalExpense>
{
    public void Configure(EntityTypeBuilder<OperationalExpense> builder)
    {
        builder.ToTable("OperationalExpenses", t =>
        {
            t.HasCheckConstraint("CK_OperationalExpenses_Amount_NonNegative", "[Amount] >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.ExpenseDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Category)
            .HasConversion<string>()
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(OperationalExpense.MaxNoteLength);

        builder.Property(x => x.RelatedZoneId);

        builder.Property(x => x.RelatedCropSeasonId);

        builder.Property(x => x.RelatedCareTaskId);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasQueryFilter(x => !x.IsDeleted);
        builder.HasIndex(x => x.MemberOrchardId).HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.RelatedZoneId);
        builder.HasIndex(x => x.ExpenseDate);
        builder.HasIndex(x => x.RelatedCropSeasonId);
        builder.HasIndex(x => x.RelatedCareTaskId);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RelatedZone)
            .WithMany()
            .HasForeignKey(x => x.RelatedZoneId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        builder.HasOne(x => x.RelatedCropSeason)
            .WithMany()
            .HasForeignKey(x => x.RelatedCropSeasonId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        builder.HasOne(x => x.RelatedCareTask)
            .WithMany()
            .HasForeignKey(x => x.RelatedCareTaskId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);
    }
}
