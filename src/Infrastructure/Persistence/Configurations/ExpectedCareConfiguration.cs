using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ExpectedCareConfiguration : IEntityTypeConfiguration<ExpectedCare>
{
    public void Configure(EntityTypeBuilder<ExpectedCare> builder)
    {
        builder.ToTable("ExpectedCares");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CropSeasonStageId)
            .IsRequired();

        builder.Property(x => x.CareActionId)
            .IsRequired();

        builder.Property(x => x.ExpectedDate)
            .HasColumnType("date")
            .IsRequired();

        builder.HasIndex(x => x.CropSeasonStageId);
        builder.HasIndex(x => x.CareActionId);
        builder.HasIndex(x => x.ExpectedDate);

        builder.HasOne(x => x.CropSeasonStage)
            .WithMany(x => x.ExpectedCares)
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CareAction)
            .WithMany()
            .HasForeignKey(x => x.CareActionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
