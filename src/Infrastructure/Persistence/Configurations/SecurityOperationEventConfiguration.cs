using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SecurityOperationEventConfiguration : IEntityTypeConfiguration<SecurityOperationEvent>
{
    public void Configure(EntityTypeBuilder<SecurityOperationEvent> builder)
    {
        builder.ToTable("SecurityOperationEvents", table =>
        {
            table.HasCheckConstraint("CK_SecurityOperationEvents_Step", "[Step] IN ('Revocation', 'Unlock')");
            table.HasCheckConstraint("CK_SecurityOperationEvents_State",
                "[State] IN ('IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Step).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(x => new { x.OperationId, x.Step, x.State }).IsUnique();
        builder.HasOne<SecurityOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.NoAction);
    }
}
