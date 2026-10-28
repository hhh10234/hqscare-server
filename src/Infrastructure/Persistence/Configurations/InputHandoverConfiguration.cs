using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class InputHandoverConfiguration : IEntityTypeConfiguration<InputHandover>
{
    public void Configure(EntityTypeBuilder<InputHandover> builder)
    {
        builder.ToTable("InputHandovers");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.HandoverCode)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.HandoverDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.ConfirmedAt);

        builder.Property(x => x.ConfirmedBy);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.InputCampaign)
            .WithMany(x => x.InputHandovers)
            .HasForeignKey(x => x.InputCampaignId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.HandoverCode)
            .IsUnique()
            .HasDatabaseName("UX_InputHandovers_HandoverCode");

        builder.HasIndex(x => x.InputCampaignId)
            .HasDatabaseName("IX_InputHandovers_InputCampaignId");

        builder.HasIndex(x => x.MemberOrchardId)
            .HasDatabaseName("IX_InputHandovers_MemberOrchardId");

        builder.HasMany(x => x.InputHandoverLines)
            .WithOne(x => x.InputHandover)
            .HasForeignKey(x => x.InputHandoverId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.InputHandoverLines)
            .HasField("_handoverLines")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
