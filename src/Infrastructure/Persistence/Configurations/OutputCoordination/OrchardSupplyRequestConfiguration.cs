using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class OrchardSupplyRequestConfiguration : IEntityTypeConfiguration<OrchardSupplyRequest>
{
    public void Configure(EntityTypeBuilder<OrchardSupplyRequest> builder)
    {
        builder.ToTable("OrchardSupplyRequests");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.RequestCode)
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.PublishedDate)
            .HasColumnType("date");

        builder.Property(x => x.ClosureReason)
            .HasMaxLength(500);

        builder.Property(x => x.ClosedAt);

        builder.Property(x => x.RegistrationClosedAt);

        builder.Property(x => x.RegistrationClosedBy);

        builder.Ignore(x => x.RegistrationClosed);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.OutputContract)
            .WithMany(x => x.OrchardSupplyRequests)
            .HasForeignKey(x => x.OutputContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.RequestCode)
            .IsUnique()
            .HasDatabaseName("UX_OrchardSupplyRequests_RequestCode");

        builder.HasIndex(x => x.OutputContractId)
            .HasDatabaseName("IX_OrchardSupplyRequests_OutputContractId");

        builder.HasMany(x => x.SupplyRequestItems)
            .WithOne(x => x.OrchardSupplyRequest)
            .HasForeignKey(x => x.OrchardSupplyRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.SupplyRequestItems)
            .HasField("_requestItems")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
