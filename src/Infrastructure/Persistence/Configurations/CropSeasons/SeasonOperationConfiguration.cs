using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SeasonOperationConfiguration : IEntityTypeConfiguration<SeasonOperation>
{
    public void Configure(EntityTypeBuilder<SeasonOperation> builder)
    {
        builder.ToTable("SeasonOperations", table =>
            table.HasCheckConstraint("CK_SeasonOperations_Payload", "ISJSON([Payload]) = 1"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Sequence).UseIdentityColumn();
        builder.Property(x => x.Kind).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Payload).IsRequired();
        builder.Property(x => x.Snapshot).IsRequired();
        builder.HasIndex(x => x.RequestId).IsUnique();
        builder.HasIndex(x => new { x.CropSeasonId, x.Sequence }).IsUnique();
        builder.HasIndex(x => new { x.Kind, x.Sequence });
        builder.HasOne<CropSeason>().WithMany().HasForeignKey(x => x.CropSeasonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecordedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
