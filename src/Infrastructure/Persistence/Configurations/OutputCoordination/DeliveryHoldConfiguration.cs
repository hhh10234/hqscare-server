using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class DeliveryHoldConfiguration : IEntityTypeConfiguration<DeliveryHold>
{
    public void Configure(EntityTypeBuilder<DeliveryHold> builder)
    {
        builder.ToTable("DeliveryHolds", table =>
        {
            table.HasCheckConstraint("CK_DeliveryHolds_Independent", "[HandlerId] <> [AssignedVerifierId]");
            table.HasCheckConstraint("CK_DeliveryHolds_Release",
                "([ReleasedAt] IS NULL AND [ReleaseReference] IS NULL) OR ([ReleasedAt] IS NOT NULL AND [ReleasedAt] >= [HeldAt] AND [ReleaseReference] IS NOT NULL AND LEN([ReleaseReference]) > 0)");
        });
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Reason).HasMaxLength(500).IsRequired();
        builder.Property(h => h.ReleaseReference).HasMaxLength(500);
        builder.Property(h => h.RowVersion).IsRowVersion();
        builder.HasIndex(h => new { h.CropSeasonId, h.RequestId }).IsUnique();
        builder.HasIndex(h => h.CropSeasonId).HasFilter("[ReleasedAt] IS NULL");
        builder.HasOne<CropSeason>().WithMany().HasForeignKey(h => h.CropSeasonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(h => h.HandlerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(h => h.AssignedVerifierId).OnDelete(DeleteBehavior.Restrict);
    }
}
