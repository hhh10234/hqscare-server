using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskCompletionProjectionTextChunkConfiguration : IEntityTypeConfiguration<CareTaskCompletionProjectionTextChunk>
{
    public void Configure(EntityTypeBuilder<CareTaskCompletionProjectionTextChunk> builder)
    {
        builder.ToTable("CareTaskCompletionProjectionTextChunks", t =>
        {
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionTextChunks_Ordinals",
                "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [ChunkOrdinal] >= 0 AND [ChunkOrdinal] <= 9007199254740991");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionTextChunks_TextField",
                "[TextField] IN ('completionNotes', 'reworkReason')");
        });

        builder.HasKey(x => new { x.DatasetId, x.RecordOrdinal, x.TextField, x.ChunkOrdinal });

        builder.Property(x => x.DatasetId)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.RecordOrdinal)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.TextField)
            .HasMaxLength(CareTaskCompletionProjectionTextChunk.MaxTextFieldLength)
            .IsRequired();

        builder.Property(x => x.ChunkOrdinal)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.Text)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.HasOne<CareTaskCompletionProjectionRecord>()
            .WithMany()
            .HasPrincipalKey(r => new { r.DatasetId, r.RecordOrdinal })
            .HasForeignKey(c => new { c.DatasetId, c.RecordOrdinal })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
