using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed partial class CareTask
{
    public Result Start(DateTimeOffset startedAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        Status = CareTaskStatus.InProgress;
        StartedAt = startedAt;
        return Result.Success();
    }

    public Result<ProgressUpdate> AddProgress(
        Guid? workerId,
        DateTimeOffset updateTime,
        string note,
        ProgressIssue issueFlag = ProgressIssue.None)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<ProgressUpdate>(CareTaskErrors.InvalidStatusTransition);
        }

        var progressResult = ProgressUpdate.Create(Id, workerId, updateTime, note, issueFlag);
        if (progressResult.IsFailure)
        {
            return Result.Failure<ProgressUpdate>(progressResult.Error);
        }

        if (Status == CareTaskStatus.Scheduled)
        {
            Status = CareTaskStatus.InProgress;
            StartedAt ??= updateTime;
        }

        _progressUpdates.Add(progressResult.Value);
        return Result.Success(progressResult.Value);
    }

    public Result ReportCompletion(
        DateTimeOffset completedAt,
        IEnumerable<Guid>? photoAttachmentIds,
        string? completionNotes = null,
        Guid? actingWorkerId = null)
    {
        if (Status != CareTaskStatus.InProgress)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (ExecutionMethod == CareTaskExecutionMethod.Worker &&
            (!actingWorkerId.HasValue || actingWorkerId.Value == Guid.Empty))
        {
            return Result.Failure(CareTaskErrors.OnlyWorkerCanReportCompletion);
        }

        var recordResult = TaskCompletionRecord.Create(
            completedAt,
            actingWorkerId,
            completionNotes,
            photoAttachmentIds);

        if (recordResult.IsFailure)
        {
            return Result.Failure(recordResult.Error);
        }

        CompletionPayload = new TaskCompletionPayload(
            recordResult.Value,
            CompletionPayload?.History ?? []);

        Status = CareTaskStatus.Completed;
        CompletedAt = completedAt;
        IsInvitationActive = false;
        CompletionRevision = checked(CompletionRevision + 1);

        return Result.Success();
    }

    public Result RequestRework(
        Guid actorUserId,
        Guid orchardOwnerUserId,
        string reworkReason,
        DateTimeOffset requestedAt)
    {
        if (actorUserId == Guid.Empty || orchardOwnerUserId == Guid.Empty || actorUserId != orchardOwnerUserId)
        {
            return Result.Failure(CareTaskErrors.OnlyOwnerCanVerify);
        }

        if (Status != CareTaskStatus.Completed || CurrentCompletion is null)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (string.IsNullOrWhiteSpace(reworkReason))
        {
            return Result.Failure(CareTaskErrors.ReworkReasonRequired);
        }

        var stampedRecord = CurrentCompletion.MarkReworkRequested(
            reworkReason.Trim(),
            requestedAt,
            actorUserId);

        var updatedHistory = CompletionHistory.Append(stampedRecord).ToArray();
        CompletionPayload = new TaskCompletionPayload(current: null, updatedHistory);

        Status = CareTaskStatus.InProgress;
        ReworkReason = reworkReason.Trim();
        IsInvitationActive = ExecutionMethod == CareTaskExecutionMethod.Worker;
        CompletionRevision = checked(CompletionRevision + 1);

        return Result.Success();
    }

    public Result Verify(
        Guid actorUserId,
        Guid orchardOwnerUserId,
        DateTimeOffset verifiedAt,
        IReadOnlyCollection<TaskResourceVerificationInput>? resourceVerifications = null,
        DateOnly? actualVerifiedDate = null,
        decimal? totalLaborCost = null)
    {
        if (actorUserId == Guid.Empty || orchardOwnerUserId == Guid.Empty || actorUserId != orchardOwnerUserId)
        {
            return Result.Failure(CareTaskErrors.OnlyOwnerCanVerify);
        }

        if (Status != CareTaskStatus.Completed || CurrentCompletion is null)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (totalLaborCost.HasValue && totalLaborCost.Value < 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if (_resources.Count > 0 && resourceVerifications is null)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if (resourceVerifications is not null && resourceVerifications.Count != _resources.Count)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        var verificationMap = new Dictionary<Guid, TaskResourceVerificationInput>();
        if (resourceVerifications is not null)
        {
            foreach (var input in resourceVerifications)
            {
                if (input is null || input.InventoryItem is null)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (input.InventoryItemId == Guid.Empty || input.InventoryItem.Id != input.InventoryItemId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (input.InventoryItem.MemberOrchardId != MemberOrchardId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!verificationMap.TryAdd(input.InventoryItemId, input))
                {
                    return Result.Failure(CareTaskErrors.DuplicateAssignment);
                }
            }
        }

        // Validate all resources before mutating any aggregate
        foreach (var resource in _resources)
        {
            if (!verificationMap.TryGetValue(resource.InventoryItemId, out var input))
            {
                return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
            }

            var item = input.InventoryItem;
            var validation = TaskResourceInventoryPlan.Validate(item, resource.PlannedQuantity, resource.ReservedQuantity);
            if (validation.IsFailure)
            {
                return validation;
            }

            if (item.ItemType == InventoryItemType.ConsumableMaterial)
            {
                if (!input.ActualQuantityUsed.HasValue || input.ActualQuantityUsed.Value < 0m)
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }
            }
            else if (item.ItemType == InventoryItemType.ReusableTool)
            {
                if (!input.ReturnedQuantity.HasValue || input.ReturnedQuantity.Value < 0m ||
                    !input.DamagedQuantity.HasValue || input.DamagedQuantity.Value < 0m ||
                    !input.LostQuantity.HasValue || input.LostQuantity.Value < 0m)
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                if (!TaskResourceInventoryPlan.IsWhole(input.ReturnedQuantity.Value) ||
                    !TaskResourceInventoryPlan.IsWhole(input.DamagedQuantity.Value) ||
                    !TaskResourceInventoryPlan.IsWhole(input.LostQuantity.Value))
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                if ((input.ReturnedQuantity.Value + input.DamagedQuantity.Value + input.LostQuantity.Value) != resource.PlannedQuantity)
                {
                    return Result.Failure(CareTaskErrors.ToolQuantityMismatch);
                }

                decimal shortage = resource.PlannedQuantity - resource.ReservedQuantity;
                if (shortage > 0m && item.AvailableQuantity < shortage)
                {
                    return Result.Failure(InventoryItemErrors.InsufficientSourcePool);
                }
            }
        }

        DateOnly? nextExpectedDate = null;
        if (CycleIntervalDays is > 0)
        {
            var verificationDay = DateOnly.FromDateTime(verifiedAt.ToOffset(TimeSpan.FromHours(7)).DateTime);
            var baseDate = actualVerifiedDate ?? verificationDay;
            nextExpectedDate = CarePlanDates.AddDays(baseDate, CycleIntervalDays.Value);
            if (nextExpectedDate is not { } nextDate)
            {
                var invalidInput = actualVerifiedDate.HasValue
                    && CarePlanDates.AddDays(verificationDay, CycleIntervalDays.Value).HasValue;
                return Result.Failure(invalidInput
                    ? CareTaskErrors.VerificationDateOutOfRange
                    : CareTaskErrors.NextOccurrenceDateOutOfRange);
            }

            if (ExpectedCare is { CareAction: { Recurrence: CareActionRecurrence.Recurring } action } care
                && care.OccurrenceNumber == ExpectedCareOccurrenceNumber
                && care.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                && !CarePlanDates.CanSetDueWindow(nextDate, action.AllowedToleranceDays))
            {
                return Result.Failure(CareTaskErrors.NextOccurrenceDateOutOfRange);
            }
        }

        // Apply inventory reconciliation atomically
        foreach (var resource in _resources)
        {
            var input = verificationMap[resource.InventoryItemId];
            var item = input.InventoryItem;
            decimal? costBasis = item.WeightedAverageCost;

            if (item.ItemType == InventoryItemType.ConsumableMaterial)
            {
                decimal actualUsed = input.ActualQuantityUsed!.Value;

                // Release 100% of this task's own reservation
                if (resource.ReservedQuantity > 0m)
                {
                    TaskResourceInventoryPlan.Release(item, resource.ReservedQuantity, verifiedAt);
                    resource.SetReservedQuantity(0m);
                }

                // Deduct ActualQuantityUsed from OnHandQuantity
                if (actualUsed > 0m)
                {
                    TaskResourceInventoryPlan.RequireSuccess(item.ConsumeMaterial(
                        actualUsed,
                        verifiedAt,
                        MovementSourceType.TaskUsage,
                        Id,
                        "CareTask verification consumption"));
                }

                TaskResourceInventoryPlan.RequireSuccess(resource.RecordMaterialVerification(actualUsed, costBasis));
            }
            else if (item.ItemType == InventoryItemType.ReusableTool)
            {
                decimal returned = input.ReturnedQuantity!.Value;
                decimal damaged = input.DamagedQuantity!.Value;
                decimal lost = input.LostQuantity!.Value;
                decimal own = resource.ReservedQuantity;
                decimal shortage = resource.PlannedQuantity - own;

                if (shortage > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Available, ToolStatus.Reserved, shortage, verifiedAt);
                }

                if (returned > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Available, returned, verifiedAt);
                }

                if (damaged > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Damaged, damaged, verifiedAt);
                }

                if (lost > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Lost, lost, verifiedAt);
                }

                resource.SetReservedQuantity(0m);
                TaskResourceInventoryPlan.RequireSuccess(resource.RecordToolVerification(returned, damaged, lost, costBasis));
            }
        }

        if (nextExpectedDate.HasValue)
        {
            NextExpectedDate = nextExpectedDate;
        }

        Status = CareTaskStatus.Verified;
        VerifiedAt = verifiedAt;
        VerifiedByUserId = actorUserId;
        TotalLaborCost = totalLaborCost;
        IsInvitationActive = false;

        return Result.Success();
    }
}
