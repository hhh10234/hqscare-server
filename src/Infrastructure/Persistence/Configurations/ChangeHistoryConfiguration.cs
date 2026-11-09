using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ChangeHistoryConfiguration : IEntityTypeConfiguration<ChangeHistory>
{
    public void Configure(EntityTypeBuilder<ChangeHistory> builder)
    {
        builder.ToTable("ChangeHistories", t =>
        {
            t.HasCheckConstraint("CK_ChangeHistories_Action", "[Action] IN ('Create', 'Update', 'Delete', 'StatusChange')");
            t.HasCheckConstraint("CK_ChangeHistories_ActorType", "[ActorType] IN ('User', 'WorkerToken', 'BackgroundJob')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.EntityType)
            .HasMaxLength(ChangeHistory.MaxEntityTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.EntityId)
            .IsRequired();

        builder.Property(x => x.Action)
            .HasMaxLength(ChangeHistory.MaxActionLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.ChangedFields);

        builder.Property(x => x.OldValues);

        builder.Property(x => x.NewValues);

        builder.Property(x => x.Reason)
            .HasMaxLength(ChangeHistory.MaxReasonLength);

        builder.Property(x => x.ChangedBy);

        builder.Property(x => x.ActorType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(ActorType.User)
            .IsRequired();

        builder.Property(x => x.ChangedAt)
            .IsRequired();

        builder.Property(x => x.ClientIp)
            .HasMaxLength(ChangeHistory.MaxClientIpLength)
            .IsUnicode(false);

        builder.HasIndex(x => new { x.ChangedAt, x.Id })
            .HasFilter("[ClientIp] IS NOT NULL");

        builder.HasIndex(x => new { x.EntityType, x.EntityId, x.ChangedAt })
            .IsDescending(false, false, true);

        builder.HasOne(x => x.Changer)
            .WithMany()
            .HasForeignKey(x => x.ChangedBy)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
