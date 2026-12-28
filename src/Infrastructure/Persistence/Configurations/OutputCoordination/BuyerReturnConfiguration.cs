using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class BuyerReturnConfiguration : IEntityTypeConfiguration<BuyerReturn>
{
    public void Configure(EntityTypeBuilder<BuyerReturn> builder)
    {
        // AMENDMENT-v0.9 §3 (UC-096).
        builder.ToTable("BuyerReturns", t => t.HasCheckConstraint("CK_BuyerReturns_ReasonGroup",
            "[ReasonGroup] IN ('Quality','PesticideResidue','WrongSpecification','Other')"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ReasonGroup).HasConversion<string>().HasMaxLength(30).IsUnicode(false);
        builder.Property(x => x.Note).HasMaxLength(BuyerShipment.MaxNoteLength);
        builder.HasMany(x => x.Lines).WithOne(x => x.BuyerReturn).HasForeignKey(x => x.BuyerReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}
