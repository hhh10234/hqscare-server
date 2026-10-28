using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class HarvestGradeQuantityConfiguration : IEntityTypeConfiguration<HarvestGradeQuantity>
{
    public void Configure(EntityTypeBuilder<HarvestGradeQuantity> builder)
    {
        builder.ToTable("HarvestGradeQuantities", t =>
        {
            t.HasCheckConstraint("CHK_HarvestGradeQuantities_Quantity", "[Quantity] > 0 AND [Quantity] <= 99999999999999.9999");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.HarvestRecordId)
            .IsRequired();

        builder.Property(x => x.HarvestGradeId)
            .IsRequired();

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.HasIndex(x => new { x.HarvestRecordId, x.HarvestGradeId })
            .IsUnique()
            .HasDatabaseName("UQ_HarvestGradeQuantities_Record_Grade");

        builder.HasIndex(x => x.HarvestGradeId)
            .HasDatabaseName("IX_HarvestGradeQuantities_HarvestGradeId");

        builder.HasOne(x => x.HarvestRecord)
            .WithMany(x => x.GradeQuantities)
            .HasForeignKey(x => x.HarvestRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.HarvestGrade)
            .WithMany()
            .HasForeignKey(x => x.HarvestGradeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
