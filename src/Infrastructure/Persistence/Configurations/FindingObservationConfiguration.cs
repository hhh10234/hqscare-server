using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class FindingObservationConfiguration : IEntityTypeConfiguration<FindingObservation>
{
    public void Configure(EntityTypeBuilder<FindingObservation> builder)
    {
        builder.ToTable("FindingObservations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.FindingId)
            .IsRequired();

        builder.Property(x => x.ObservationDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Observation)
            .HasMaxLength(1000)
            .IsRequired();

        builder.HasIndex(x => x.FindingId);

        builder.HasOne(x => x.Finding)
            .WithMany(x => x.Observations)
            .HasForeignKey(x => x.FindingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
