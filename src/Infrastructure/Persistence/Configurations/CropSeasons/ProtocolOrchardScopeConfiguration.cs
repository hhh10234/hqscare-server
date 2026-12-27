using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ProtocolOrchardScopeConfiguration : IEntityTypeConfiguration<ProtocolOrchardScope>
{
    public void Configure(EntityTypeBuilder<ProtocolOrchardScope> builder)
    {
        builder.ToTable("ProtocolOrchardScopes", table =>
        {
            table.HasCheckConstraint(
                "CK_ProtocolOrchardScopes_ValidRange",
                "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
            table.HasCheckConstraint(
                "CK_ProtocolOrchardScopes_State",
                "[State] IN ('Proposed', 'Granted', 'Excluded', 'Suspended', 'Cancelled')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ValidFrom).HasColumnType("date");
        builder.Property(x => x.ValidTo).HasColumnType("date");
        builder.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Reason).HasMaxLength(VarietyLifecycle.MaxChangeSummaryLength);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId, x.ValidFrom })
            .IsUnique()
            .HasFilter("[State] = 'Granted'")
            .HasDatabaseName("UQ_ProtocolOrchardScopes_GrantStart");

        builder.HasIndex(x => new { x.MemberOrchardId, x.VarietyId, x.ValidFrom, x.ValidTo })
            .IncludeProperties(x => new { x.State, x.VarietyLifecycleId });

        builder.HasOne<VarietyLifecycle>()
            .WithMany()
            .HasForeignKey(x => new { x.VarietyLifecycleId, x.VarietyId })
            .HasPrincipalKey(x => new { x.Id, x.VarietyId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<MemberOrchard>()
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ProtocolOrchardScope>()
            .WithMany()
            .HasForeignKey(x => x.ReplacesScopeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
