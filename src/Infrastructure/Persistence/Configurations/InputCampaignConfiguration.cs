using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputCampaignConfiguration : IEntityTypeConfiguration<InputCampaign>
{
    public void Configure(EntityTypeBuilder<InputCampaign> builder)
    {
        builder.ToTable("InputCampaigns", t => t.HasCheckConstraint("CK_InputCampaigns_RegistrationPeriod", "[RegistrationStartDate] IS NULL OR [RegistrationStartDate] <= [RegistrationDeadline]"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CampaignCode).HasMaxLength(35).IsUnicode(false).IsRequired();
        builder.HasIndex(x => x.CampaignCode).IsUnique().HasDatabaseName("UX_InputCampaigns_CampaignCode");
        builder.Property(x => x.RegistrationStartDate).HasColumnType("date");
        builder.Property(x => x.ExpectedDeliveryDate).HasColumnType("date");

        builder.Property(x => x.CampaignName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Mode)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.SupplierArrangement)
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.RegistrationDeadline)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DeliveryWindowNote)
            .HasMaxLength(500);

        builder.Property(x => x.Notes)
            .HasMaxLength(1000);

        builder.HasMany(x => x.CampaignItems)
            .WithOne(x => x.InputCampaign)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.InputDemands)
            .WithOne(x => x.InputCampaign)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(x => x.SupplierDeliveries)
            .WithOne(x => x.InputCampaign)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.InputHandovers)
            .WithOne(x => x.InputCampaign)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
