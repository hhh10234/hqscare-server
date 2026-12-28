using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class VarietyLifecycleConfiguration : IEntityTypeConfiguration<VarietyLifecycle>
{
    public void Configure(EntityTypeBuilder<VarietyLifecycle> builder)
    {
        builder.ToTable("VarietyLifecycles", t =>
        {
            t.HasCheckConstraint("CK_VarietyLifecycles_Version", "[Version] >= 1");
            t.HasCheckConstraint(
                "CK_VarietyLifecycles_Status",
                "[Status] IN ('Draft', 'Published', 'Superseded', 'Retired')");
            t.HasCheckConstraint(
                "CK_VarietyLifecycles_ScopeType",
                "[ScopeType] IN ('AllVarietyOrchards', 'DesignatedOrchards')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.VarietyId)
            .IsRequired();

        builder.Property(x => x.ProtocolCode)
            .HasMaxLength(VarietyLifecycle.MaxProtocolCodeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.ProtocolName)
            .HasMaxLength(VarietyLifecycle.MaxProtocolNameLength)
            .IsRequired();

        builder.Property(x => x.Version)
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(x => x.EffectiveDate)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.EffectiveTo).HasColumnType("date");

        builder.Property(x => x.ReviewOn).HasColumnType("date");

        builder.Property(x => x.IsCurrent)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(ProtocolLifecycleStatus.Draft)
            .IsRequired();

        builder.Property(x => x.StandardCode)
            .HasMaxLength(VarietyLifecycle.MaxStandardCodeLength)
            .IsUnicode(false)
            .HasDefaultValue(VarietyLifecycle.DefaultStandardCode)
            .IsRequired();

        builder.Property(x => x.StandardVersion)
            .HasMaxLength(VarietyLifecycle.MaxStandardVersionLength)
            .IsUnicode(false)
            .HasDefaultValue(VarietyLifecycle.DefaultStandardVersion)
            .IsRequired();

        builder.Property(x => x.TechnicalReference)
            .HasMaxLength(VarietyLifecycle.MaxTechnicalReferenceLength);

        builder.Property(x => x.ScopeType)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsUnicode(false)
            .HasDefaultValue(ProtocolScopeType.AllVarietyOrchards)
            .IsRequired();

        builder.Property(x => x.ApprovedByUserId);

        builder.Property(x => x.ApproverFullName)
            .HasMaxLength(VarietyLifecycle.MaxApproverFullNameLength);

        builder.Property(x => x.ApproverTechnicalTitle)
            .HasMaxLength(VarietyLifecycle.MaxApproverTechnicalTitleLength);

        builder.Property(x => x.ApproverCredentialRef)
            .HasMaxLength(VarietyLifecycle.MaxApproverCredentialRefLength);

        builder.Property(x => x.ApprovedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.ChangeSummary)
            .HasMaxLength(VarietyLifecycle.MaxChangeSummaryLength);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.VarietyId, x.Version })
            .IsUnique()
            .HasDatabaseName("UQ_VarietyLifecycle_Variety_Version");

        builder.HasIndex(x => x.VarietyId)
            .IsUnique()
            .HasFilter("[IsCurrent] = 1")
            .HasDatabaseName("UQ_Current_VarietyLifecycle_Variety");

        builder.HasIndex(x => x.VarietyId);
        builder.HasIndex(x => x.ApprovedByUserId);
        builder.HasIndex(x => x.EffectiveDate);

        builder.HasOne(x => x.Variety)
            .WithMany()
            .HasForeignKey(x => x.VarietyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ApprovedByUser)
            .WithMany()
            .HasForeignKey(x => x.ApprovedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<VarietyLifecycle>()
            .WithMany()
            .HasForeignKey(x => new { x.BaseLifecycleId, x.VarietyId })
            .HasPrincipalKey(x => new { x.Id, x.VarietyId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(x => x.Stages)
            .WithOne(x => x.VarietyLifecycle)
            .HasForeignKey(x => x.VarietyLifecycleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
