using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed partial class CareTask
{
    public Result<TaskResourceReservationOutcome> AddPlannedResource(
        InventoryItem inventoryItem,
        decimal plannedQuantity,
        DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem is null || inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.CrossOrchardTarget);
        }

        if (_resources.Any(r => r.InventoryItemId == inventoryItem.Id))
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DuplicateAssignment);
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, plannedQuantity, 0m);
        if (validation.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(validation.Error);
        }

        decimal own = inventoryItem.ItemType == InventoryItemType.ReusableTool
            ? Math.Min(plannedQuantity, inventoryItem.AvailableQuantity)
            : plannedQuantity;
        var resourceResult = TaskResource.Create(Id, inventoryItem.Id, plannedQuantity, own);
        if (resourceResult.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(resourceResult.Error);
        }

        ReserveInventory(inventoryItem, own, occurredAt);
        _resources.Add(resourceResult.Value);
        return Result.Success(CreateReservationOutcome(resourceResult.Value, inventoryItem));
    }

    private static void ReserveInventory(InventoryItem item, decimal quantity, DateTimeOffset at)
    {
        if (quantity == 0m)
        {
            return;
        }

        if (item.ItemType == InventoryItemType.ReusableTool)
        {
            TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Available, ToolStatus.Reserved, quantity, at);
        }
        else
        {
            TaskResourceInventoryPlan.RequireSuccess(item.ReserveMaterial(quantity));
        }
    }

    private static TaskResourceReservationOutcome CreateReservationOutcome(TaskResource resource, InventoryItem item)
    {
        decimal shortage = item.ItemType == InventoryItemType.ReusableTool
            ? resource.PlannedQuantity - resource.ReservedQuantity
            : Math.Max(0m, -item.MaterialAvailableQuantity);
        return new TaskResourceReservationOutcome(resource,
            shortage > 0m ? new TaskResourceShortageWarning(item.Id, shortage) : null);
    }

    public Result<TaskResourceReservationOutcome> UpdatePlannedResourceQuantity(
        InventoryItem inventoryItem,
        decimal newPlannedQuantity,
        DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem is null || inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.CrossOrchardTarget);
        }

        var resource = _resources.FirstOrDefault(r => r.InventoryItemId == inventoryItem.Id);
        if (resource is null)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.NotFound(Id));
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, resource.PlannedQuantity, resource.ReservedQuantity);
        if (validation.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(validation.Error);
        }

        if (newPlannedQuantity <= 0m ||
            (inventoryItem.ItemType == InventoryItemType.ReusableTool && !TaskResourceInventoryPlan.IsWhole(newPlannedQuantity)))
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.InvalidResourceQuantity);
        }

        decimal delta = newPlannedQuantity - resource.PlannedQuantity;
        decimal own = resource.ReservedQuantity;
        if (delta > 0m)
        {
            decimal additional = inventoryItem.ItemType == InventoryItemType.ReusableTool
                ? Math.Min(delta, inventoryItem.AvailableQuantity)
                : delta;
            ReserveInventory(inventoryItem, additional, occurredAt);
            TaskResourceInventoryPlan.RequireSuccess(resource.UpdatePlannedQuantity(newPlannedQuantity));
            resource.SetReservedQuantity(own + additional);
        }
        else
        {
            decimal release = Math.Max(0m, own - newPlannedQuantity);
            TaskResourceInventoryPlan.Release(inventoryItem, release, occurredAt);
            resource.SetReservedQuantity(own - release);
            TaskResourceInventoryPlan.RequireSuccess(resource.UpdatePlannedQuantity(newPlannedQuantity));
        }

        return Result.Success(CreateReservationOutcome(resource, inventoryItem));
    }

    public Result RemovePlannedResource(InventoryItem inventoryItem, DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure(CareTaskErrors.CrossOrchardTarget);
        }

        var resource = _resources.FirstOrDefault(r => r.InventoryItemId == inventoryItem.Id);
        if (resource is null)
        {
            return Result.Failure(CareTaskErrors.NotFound(Id));
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, resource.PlannedQuantity, resource.ReservedQuantity);
        if (validation.IsFailure)
        {
            return validation;
        }

        TaskResourceInventoryPlan.Release(inventoryItem, resource.ReservedQuantity, occurredAt);
        resource.SetReservedQuantity(0m);

        _resources.Remove(resource);
        return Result.Success();
    }
}
