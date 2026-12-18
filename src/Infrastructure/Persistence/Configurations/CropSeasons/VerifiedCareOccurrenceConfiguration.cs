using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class VerifiedCareOccurrenceConfiguration : IEntityTypeConfiguration<VerifiedCareOccurrence>
{
    internal const string ExpectedCareOccurrenceIndex = "IX_VerifiedCareOccurrences_ExpectedCareId_OccurrenceNumber";

    public void Configure(EntityTypeBuilder<VerifiedCareOccurrence> builder)
    {
        builder.ToTable("VerifiedCareOccurrences");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ExpectedDate).HasColumnType("date");
        builder.Property(x => x.DueDate).HasColumnType("date");
        builder.HasIndex(x => new { x.ExpectedCareId, x.OccurrenceNumber }).IsUnique();
        builder.HasIndex(x => x.DueDate);

        builder.HasOne(x => x.ExpectedCare)
            .WithMany(x => x.VerifiedOccurrences)
            .HasForeignKey(x => x.ExpectedCareId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CareTask>()
            .WithMany()
            .HasForeignKey(x => x.VerifiedCareTaskId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
