using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SeasonProductionSummaryConfiguration : IEntityTypeConfiguration<SeasonProductionSummary>
{
    public void Configure(EntityTypeBuilder<SeasonProductionSummary> builder)
    {
        builder.ToTable("SeasonProductionSummaries", t =>
        {
            t.HasCheckConstraint("CHK_SeasonProductionSummaries_TotalYield", "[TotalYield] > 0 AND [TotalYield] <= 99999999999999.9999");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CropSeasonId)
            .IsRequired();

        builder.Property(x => x.TotalYield)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.PublicationDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.PublishedAt)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.PublishedByUserId)
            .IsRequired();

        builder.Property(x => x.IsPublished)
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.CropSeasonId)
            .IsUnique()
            .HasDatabaseName("UQ_SeasonProductionSummaries_CropSeason");

        builder.HasIndex(x => x.PublishedByUserId)
            .HasDatabaseName("IX_SeasonProductionSummaries_PublishedByUserId");

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PublishedByUser)
            .WithMany()
            .HasForeignKey(x => x.PublishedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.SummaryGrades)
            .WithOne(x => x.SeasonProductionSummary)
            .HasForeignKey(x => x.SeasonProductionSummaryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.SummaryGrades)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
