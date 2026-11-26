using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class OutputContractConfiguration : IEntityTypeConfiguration<OutputContract>
{
    public void Configure(EntityTypeBuilder<OutputContract> builder)
    {
        builder.ToTable("OutputContracts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ContractCode)
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.BuyerName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.SigningDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.ExpiryDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.HandoverDate)
            .HasColumnType("date");

        builder.Property(x => x.FinalHandoverDocumentRef)
            .HasMaxLength(500);

        builder.Property(x => x.Notes)
            .HasMaxLength(1000);

        builder.Property(x => x.CompletedAt);

        // Primary final handover document (UC-031); FinalHandoverDocumentRef keeps the same identifier as text.
        builder.HasOne<Attachment>()
            .WithMany()
            .HasForeignKey(x => x.PrimaryFinalAttachmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Only completion sets these columns; contracts completed before this column existed may keep them null.
        builder.ToTable(t => t.HasCheckConstraint("CK_OutputContracts_CompletionMetadata",
            "[Status] <> 1 OR ([CompletedAt] IS NULL AND [PrimaryFinalAttachmentId] IS NULL)"));

        builder.HasIndex(x => x.ContractCode)
            .IsUnique()
            .HasDatabaseName("UX_OutputContracts_ContractCode");

        builder.HasMany(x => x.ContractItems)
            .WithOne(x => x.OutputContract)
            .HasForeignKey(x => x.OutputContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.OrchardSupplyRequests)
            .WithOne(x => x.OutputContract)
            .HasForeignKey(x => x.OutputContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.OrchardSupplyRequests)
            .HasField("_supplyRequests")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
