using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class ProgressUpdateConfiguration : IEntityTypeConfiguration<ProgressUpdate>
{
    public void Configure(EntityTypeBuilder<ProgressUpdate> builder)
    {
        builder.ToTable("ProgressUpdates", t =>
        {
            t.HasCheckConstraint("CK_ProgressUpdates_IssueFlag", "[IssueFlag] IN ('None', 'MaterialShortage', 'ToolIssue')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.WorkerId);

        builder.Property(x => x.UpdateTime)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.IssueFlag)
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(ProgressIssue.None)
            .IsRequired();

        builder.HasIndex(x => x.CareTaskId);
        builder.HasIndex(x => x.WorkerId);

        builder.HasOne(x => x.Worker)
            .WithMany()
            .HasForeignKey(x => x.WorkerId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
