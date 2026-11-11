using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;

internal sealed class RecordTaskLaborCostCommandHandler(
    IMemberOrchardRepository orchardRepository,
    ICareTaskRepository taskRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<RecordTaskLaborCostCommand, Result>
{
    public async Task<Result> Handle(RecordTaskLaborCostCommand request, CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            // Labor cost is private to the orchard owner; a foreign orchard must look like a missing one.
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var task = await taskRepository.GetForUpdateAsync(request.TaskId, request.RowVersion, cancellationToken);
        if (task is null || task.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!task.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var amount = request.TotalLaborCost ?? throw new InvalidOperationException("Total labor cost is required.");
        var previousAmount = task.TotalLaborCost;
        var previousNote = task.LaborCostNote;
        var isCorrection = previousAmount.HasValue;

        var recordResult = task.RecordLaborCost(amount, request.LaborCostNote, request.CorrectionReason);
        if (recordResult.IsFailure)
        {
            return recordResult;
        }

        var oldValues = new Dictionary<string, object?>
        {
            [nameof(CareTask.TotalLaborCost)] = previousAmount,
            [nameof(CareTask.LaborCostNote)] = previousNote
        };

        var newValues = new Dictionary<string, object?>
        {
            [nameof(CareTask.TotalLaborCost)] = task.TotalLaborCost,
            [nameof(CareTask.LaborCostNote)] = task.LaborCostNote
        };

        var history = ChangeHistory.Create(
            entityType: nameof(CareTask),
            entityId: task.Id,
            action: "Update",
            changedFields: $"{nameof(CareTask.TotalLaborCost)},{nameof(CareTask.LaborCostNote)}",
            oldValues: JsonSerializer.Serialize(oldValues),
            newValues: JsonSerializer.Serialize(newValues),
            reason: isCorrection ? request.CorrectionReason : null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
