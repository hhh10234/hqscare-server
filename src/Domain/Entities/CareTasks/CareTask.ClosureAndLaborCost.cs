using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class CareTask
{
    public Result RecordLaborCost(decimal totalLaborCost, string? laborCostNote, string? correctionReason)
    {
        var note = string.IsNullOrWhiteSpace(laborCostNote) ? null : laborCostNote.Trim();
        var reason = string.IsNullOrWhiteSpace(correctionReason) ? null : correctionReason.Trim();

        if (totalLaborCost < 0m
            || totalLaborCost > MaxTotalLaborCost
            || decimal.Round(totalLaborCost, 2, MidpointRounding.ToEven) != totalLaborCost
            || (note is not null && note.Length > MaxLaborCostNoteLength)
            || (reason is not null && reason.Length > MaxLaborCostCorrectionReasonLength))
        {
            return Result.Failure(CareTaskErrors.InvalidLaborCost);
        }

        if (Status is not (CareTaskStatus.Completed or CareTaskStatus.Verified))
        {
            return Result.Failure(CareTaskErrors.LaborCostNotAllowed);
        }

        if (TotalLaborCost.HasValue)
        {
            if (reason is null)
            {
                return Result.Failure(CareTaskErrors.LaborCostCorrectionReasonRequired);
            }

            if (TotalLaborCost.Value == totalLaborCost && string.Equals(LaborCostNote, note, StringComparison.Ordinal))
            {
                return Result.Failure(CareTaskErrors.LaborCostUnchanged);
            }
        }

        // Zero is a valid recorded labor cost; null means not recorded yet. Costs set during verification also count as recorded.
        TotalLaborCost = totalLaborCost;
        LaborCostNote = note;

        return Result.Success();
    }

    public Result Cancel(
        string cancellationReason,
        DateTimeOffset cancelledAt,
        IEnumerable<InventoryItem>? inventoryItems = null)
        => CancelCore(cancellationReason, cancelledAt, inventoryItems, false);

    public Result CancelForProtocolChange(string reason, DateTimeOffset cancelledAt, IEnumerable<InventoryItem> inventoryItems)
        => CancelCore(reason, cancelledAt, inventoryItems, true);

    private Result CancelCore(string cancellationReason, DateTimeOffset cancelledAt,
        IEnumerable<InventoryItem>? inventoryItems, bool transition)
    {
        if (transition ? Status is not (CareTaskStatus.Scheduled or CareTaskStatus.PendingScheduling)
            : Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (string.IsNullOrWhiteSpace(cancellationReason))
        {
            return Result.Failure(CareTaskErrors.CancellationReasonRequired);
        }

        var itemMap = new Dictionary<Guid, InventoryItem>();
        if (inventoryItems is not null)
        {
            foreach (var item in inventoryItems)
            {
                if (item is null || item.MemberOrchardId != MemberOrchardId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!itemMap.TryAdd(item.Id, item))
                {
                    return Result.Failure(CareTaskErrors.DuplicateAssignment);
                }
            }
        }

        var resourcesToRelease = _resources.Where(r => r.ReservedQuantity > 0m).ToList();
        if (resourcesToRelease.Count > 0)
        {
            if (inventoryItems is null)
            {
                return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
            }

            foreach (var resource in resourcesToRelease)
            {
                if (!itemMap.TryGetValue(resource.InventoryItemId, out var item))
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                var validation = TaskResourceInventoryPlan.Validate(item, resource.PlannedQuantity, resource.ReservedQuantity);
                if (validation.IsFailure)
                {
                    return validation;
                }
            }

            foreach (var resource in resourcesToRelease)
            {
                var item = itemMap[resource.InventoryItemId];
                TaskResourceInventoryPlan.Release(item, resource.ReservedQuantity, cancelledAt);
                resource.SetReservedQuantity(0m);
            }
        }

        Status = CareTaskStatus.Cancelled;
        CancellationReason = cancellationReason.Trim();
        IsInvitationActive = false;

        return Result.Success();
    }
}
