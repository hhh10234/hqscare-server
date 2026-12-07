using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class PhiEvidenceDocumentConfiguration : IEntityTypeConfiguration<PhiEvidenceDocument>
{
    public void Configure(EntityTypeBuilder<PhiEvidenceDocument> builder)
    {
        builder.ToTable("PhiEvidenceDocuments", table =>
        {
            table.HasCheckConstraint("CK_PhiEvidenceDocuments_VersionAndStatus",
                "[CurrentVersion] > 0 AND [CurrentStatus] BETWEEN 1 AND 3 AND [Kind] BETWEEN 1 AND 7");
            table.HasCheckConstraint("CK_PhiEvidenceDocuments_Scope",
                """
                ([Kind] = 1 AND [InputProductId] IS NOT NULL AND [DeliveryLotId] IS NULL)
                OR ([Kind] IN (2, 3, 5) AND [InputProductId] IS NULL AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NULL)
                OR ([Kind] = 4 AND [InputProductId] IS NULL AND [DeliveryLotId] IS NOT NULL AND [TaskResourceId] IS NULL)
                OR ([Kind] = 6 AND [InputProductId] IS NOT NULL AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NULL)
                OR ([Kind] = 7 AND [DeliveryLotId] IS NULL AND [TaskResourceId] IS NOT NULL)
                """);
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.CropSeasonId, x.ZoneId, x.Kind });
        builder.HasIndex(x => new { x.ZoneId, x.TaskResourceId, x.Kind }).IsUnique().HasFilter("[TaskResourceId] IS NOT NULL");
        builder.HasIndex(x => new { x.ZoneId, x.Kind, x.InputProductId });
        builder.HasOne<CropSeason>().WithMany().HasForeignKey(x => x.CropSeasonId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Zone>().WithMany().HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Variety>().WithMany().HasForeignKey(x => x.VarietyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryLot>().WithMany().HasForeignKey(x => x.DeliveryLotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InputProduct>().WithMany().HasForeignKey(x => x.InputProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaskResource>().WithMany().HasForeignKey(x => x.TaskResourceId).OnDelete(DeleteBehavior.Restrict);

        foreach (var property in builder.Metadata.GetProperties().Where(property => property.Name is not
            (nameof(PhiEvidenceDocument.CurrentVersion) or nameof(PhiEvidenceDocument.CurrentStatus) or nameof(PhiEvidenceDocument.RowVersion))))
        {
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        }
    }
}
