using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputHandoverLineConfiguration : IEntityTypeConfiguration<InputHandoverLine>
{
    public void Configure(EntityTypeBuilder<InputHandoverLine> builder)
    {
        builder.ToTable("InputHandoverLines");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.HandoverQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.ReceivedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.DiscrepancyReason)
            .HasMaxLength(500);

        builder.HasOne(x => x.InputHandover)
            .WithMany(x => x.InputHandoverLines)
            .HasForeignKey(x => x.InputHandoverId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.CampaignItem)
            .WithMany(x => x.InputHandoverLines)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.InputHandoverId, x.CampaignItemId })
            .IsUnique()
            .HasDatabaseName("UX_InputHandoverLines_InputHandoverId_CampaignItemId");

        builder.HasIndex(x => x.InputHandoverId)
            .HasDatabaseName("IX_InputHandoverLines_InputHandoverId");

        builder.HasIndex(x => x.CampaignItemId)
            .HasDatabaseName("IX_InputHandoverLines_CampaignItemId");
    }
}
