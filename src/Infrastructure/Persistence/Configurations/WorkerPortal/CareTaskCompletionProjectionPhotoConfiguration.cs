using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskCompletionProjectionPhotoConfiguration : IEntityTypeConfiguration<CareTaskCompletionProjectionPhoto>
{
    public void Configure(EntityTypeBuilder<CareTaskCompletionProjectionPhoto> builder)
    {
        builder.ToTable("CareTaskCompletionProjectionPhotos", t =>
        {
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionPhotos_Ordinals",
                "[RecordOrdinal] >= -1 AND [RecordOrdinal] <= 9007199254740991 AND [PhotoOrdinal] >= 0 AND [PhotoOrdinal] <= 9007199254740991");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionPhotos_ProvenanceKind",
                "[ProvenanceKind] IN ('WorkerSession', 'OwnerOrigin')");
            t.HasCheckConstraint(
                "CK_CareTaskCompletionProjectionPhotos_ProvenanceMatch",
                "([ProvenanceKind] = 'WorkerSession' AND [SourceWorkerSessionId] IS NOT NULL AND [SourceOwnerUserId] IS NULL) OR ([ProvenanceKind] = 'OwnerOrigin' AND [SourceOwnerUserId] IS NOT NULL AND [SourceWorkerSessionId] IS NULL)");
        });

        builder.HasKey(x => new { x.DatasetId, x.RecordOrdinal, x.PhotoOrdinal });

        builder.Property(x => x.DatasetId)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.RecordOrdinal)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.PhotoOrdinal)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.AttachmentId)
            .IsRequired();

        builder.Property(x => x.ProvenanceKind)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.SourceWorkerSessionId);

        builder.Property(x => x.SourceOwnerUserId);

        builder.HasIndex(x => x.AttachmentId)
            .HasDatabaseName("IX_CareTaskCompletionProjectionPhotos_AttachmentId");

        builder.HasOne<CareTaskCompletionProjectionRecord>()
            .WithMany()
            .HasPrincipalKey(r => new { r.DatasetId, r.RecordOrdinal })
            .HasForeignKey(p => new { p.DatasetId, p.RecordOrdinal })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
