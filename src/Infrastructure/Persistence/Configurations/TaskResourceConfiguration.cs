using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class TaskResourceConfiguration : IEntityTypeConfiguration<TaskResource>
{
    public void Configure(EntityTypeBuilder<TaskResource> builder)
    {
        builder.ToTable("TaskResources", t =>
        {
            t.HasCheckConstraint("CK_TaskResources_PlannedQuantity_Positive", "[PlannedQuantity] > 0");
            t.HasCheckConstraint("CK_TaskResources_ReservedQuantity_Range", "[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [PlannedQuantity]");
            t.HasCheckConstraint("CK_TaskResources_ActualQuantityUsed_NonNegative", "[ActualQuantityUsed] IS NULL OR [ActualQuantityUsed] >= 0");
            t.HasCheckConstraint("CK_TaskResources_ReturnedQuantity_NonNegative", "[ReturnedQuantity] IS NULL OR [ReturnedQuantity] >= 0");
            t.HasCheckConstraint("CK_TaskResources_DamagedQuantity_NonNegative", "[DamagedQuantity] IS NULL OR [DamagedQuantity] >= 0");
            t.HasCheckConstraint("CK_TaskResources_LostQuantity_NonNegative", "[LostQuantity] IS NULL OR [LostQuantity] >= 0");
            t.HasCheckConstraint("CK_TaskResources_CostBasisAtPosting_NonNegative", "[CostBasisAtPosting] IS NULL OR [CostBasisAtPosting] >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.CareTaskId)
            .IsRequired();

        builder.Property(x => x.InventoryItemId)
            .IsRequired();

        builder.Property(x => x.PlannedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.ReservedQuantity)
            .HasPrecision(18, 4)
            .IsRequired()
            .HasDefaultValue(0m);

        builder.Property(x => x.ActualQuantityUsed)
            .HasPrecision(18, 4);

        builder.Property(x => x.ReturnedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.DamagedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.LostQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.CostBasisAtPosting)
            .HasPrecision(18, 4);

        builder.HasIndex(x => x.InventoryItemId);

        builder.HasIndex(x => new { x.CareTaskId, x.InventoryItemId })
            .IsUnique()
            .HasDatabaseName("UQ_TaskResource_Task_Item");

        builder.HasOne(x => x.InventoryItem)
            .WithMany()
            .HasForeignKey(x => x.InventoryItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
