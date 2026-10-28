using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputDemandConfiguration : IEntityTypeConfiguration<InputDemand>
{
    public void Configure(EntityTypeBuilder<InputDemand> builder)
    {
        builder.ToTable("InputDemands");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.RequestedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.AllocatedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.RegistrationDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.InputCampaign)
            .WithMany(x => x.InputDemands)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(x => x.CampaignItem)
            .WithMany(x => x.InputDemands)
            .HasForeignKey(x => x.CampaignItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MemberOrchardId, x.CampaignItemId })
            .IsUnique()
            .HasDatabaseName("UX_InputDemands_MemberOrchardId_CampaignItemId");

        builder.HasIndex(x => x.InputCampaignId)
            .HasDatabaseName("IX_InputDemands_InputCampaignId");

        builder.HasIndex(x => x.CampaignItemId)
            .HasDatabaseName("IX_InputDemands_CampaignItemId");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_InputDemands_MemberOrchardId");
    }
}
