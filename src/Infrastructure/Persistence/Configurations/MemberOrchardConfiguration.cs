using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class MemberOrchardConfiguration : IEntityTypeConfiguration<MemberOrchard>
{
    public void Configure(EntityTypeBuilder<MemberOrchard> builder)
    {
        builder.ToTable("MemberOrchards", t =>
        {
            t.HasCheckConstraint("CK_MemberOrchards_Status", "[Status] IN ('Active', 'Inactive')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrchardCode)
            .HasMaxLength(MemberOrchard.MaxOrchardCodeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.HasIndex(x => x.OrchardCode)
            .IsUnique();

        builder.Property(x => x.OrchardName)
            .HasMaxLength(MemberOrchard.MaxOrchardNameLength)
            .IsRequired();

        builder.Property(x => x.Address)
            .HasMaxLength(MemberOrchard.MaxAddressLength)
            .IsRequired();

        builder.Property(x => x.ApproximateArea)
            .HasPrecision(18, 4);

        builder.Property(x => x.ContactInformation)
            .HasMaxLength(MemberOrchard.MaxContactInformationLength);

        builder.Property(x => x.Boundary)
            .HasColumnType("geometry");

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(Domain.Enums.OrchardStatus.Active)
            .IsRequired();

        builder.Property(x => x.OwnerId);

        builder.HasIndex(x => x.OwnerId)
            .IsUnique()
            .HasFilter("[OwnerId] IS NOT NULL");

        builder.HasOne(x => x.Owner)
            .WithMany()
            .HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();
    }
}
