using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class TaskResource : BaseEntity
{
    private TaskResource()
    {
    }

    private TaskResource(
        Guid id,
        Guid careTaskId,
        Guid inventoryItemId,
        decimal plannedQuantity,
        decimal reservedQuantity = 0m)
        : base(id)
    {
        CareTaskId = careTaskId;
        InventoryItemId = inventoryItemId;
        PlannedQuantity = plannedQuantity;
        ReservedQuantity = reservedQuantity;
    }

    public Guid CareTaskId { get; private set; }

    public Guid InventoryItemId { get; private set; }

    public decimal PlannedQuantity { get; private set; }

    public decimal ReservedQuantity { get; private set; }

    public decimal? ActualQuantityUsed { get; private set; }

    public decimal? ReturnedQuantity { get; private set; }

    public decimal? DamagedQuantity { get; private set; }

    public decimal? LostQuantity { get; private set; }

    public decimal? CostBasisAtPosting { get; private set; }

    public CareTask? CareTask { get; private set; }

    public InventoryItem? InventoryItem { get; private set; }

    internal static Result<TaskResource> Create(
        Guid careTaskId,
        Guid inventoryItemId,
        decimal plannedQuantity,
        decimal reservedQuantity = 0m)
    {
        if (plannedQuantity <= 0m)
        {
            return Result.Failure<TaskResource>(CareTaskErrors.InvalidResourceQuantity);
        }

        return Result.Success(new TaskResource(
            Guid.NewGuid(),
            careTaskId,
            inventoryItemId,
            plannedQuantity,
            reservedQuantity));
    }

    internal void SetReservedQuantity(decimal reservedQuantity)
    {
        ReservedQuantity = reservedQuantity;
    }

    internal Result UpdatePlannedQuantity(decimal newPlannedQuantity)
    {
        if (newPlannedQuantity <= 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        PlannedQuantity = newPlannedQuantity;
        return Result.Success();
    }

    internal Result RecordMaterialVerification(decimal actualQuantityUsed, decimal? costBasisAtPosting = null)
    {
        if (actualQuantityUsed < 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        ActualQuantityUsed = actualQuantityUsed;
        CostBasisAtPosting = costBasisAtPosting;
        ReturnedQuantity = null;
        DamagedQuantity = null;
        LostQuantity = null;
        return Result.Success();
    }

    internal Result RecordToolVerification(
        decimal returnedQuantity,
        decimal damagedQuantity,
        decimal lostQuantity,
        decimal? costBasisAtPosting = null)
    {
        if (returnedQuantity < 0m || damagedQuantity < 0m || lostQuantity < 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if ((returnedQuantity + damagedQuantity + lostQuantity) != PlannedQuantity)
        {
            return Result.Failure(CareTaskErrors.ToolQuantityMismatch);
        }

        ActualQuantityUsed = null;
        ReturnedQuantity = returnedQuantity;
        DamagedQuantity = damagedQuantity;
        LostQuantity = lostQuantity;
        CostBasisAtPosting = costBasisAtPosting;
        return Result.Success();
    }
}
