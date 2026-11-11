using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class SecurityOperationConfiguration : IEntityTypeConfiguration<SecurityOperation>
{
    public void Configure(EntityTypeBuilder<SecurityOperation> builder)
    {
        builder.ToTable("SecurityOperations", table =>
        {
            table.HasCheckConstraint("CK_SecurityOperations_Type", "[Type] IN ('Unlock', 'ResetAccess', 'Deactivate')");
            table.HasCheckConstraint("CK_SecurityOperations_RevocationState",
                "[RevocationState] IN ('NotRequired', 'IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
            table.HasCheckConstraint("CK_SecurityOperations_UnlockState",
                "[UnlockState] IN ('NotRequired', 'IntentRecorded', 'DispatchStarted', 'Applied', 'NoChange', 'Rejected', 'Unknown')");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Fingerprint).HasMaxLength(SecurityOperation.FingerprintLength).IsUnicode(false).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(SecurityOperation.MaxReasonLength).IsRequired();
        builder.Property(x => x.RevocationState).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.UnlockState).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.RevocationState, x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.UnlockState, x.CreatedAt, x.Id });
        builder.HasIndex(x => x.ActorId);
        builder.HasIndex(x => x.TargetUserId);
        // Audit attribution survives independently of user lifecycle; no cascade deletion.
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.TargetUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
