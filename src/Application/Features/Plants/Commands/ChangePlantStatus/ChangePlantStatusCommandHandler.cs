using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

internal sealed class ChangePlantStatusCommandHandler(
    IPlantRepository plantRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IPlantQueries plantQueries,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ChangePlantStatusCommand, Result>
{
    private const string _statusChangeAction = "StatusChange";
    private const string _changedFields = "LifecycleStatus,StatusEffectiveDate,StatusReason";

    public async Task<Result> Handle(ChangePlantStatusCommand request, CancellationToken cancellationToken)
    {
        var newStatus = request.NewStatus ?? throw new InvalidOperationException("New status is required.");
        var effectiveDate = request.EffectiveDate ?? throw new InvalidOperationException("Effective date is required.");
        var reason = request.Reason ?? throw new InvalidOperationException("Reason is required.");

        var plant = await plantRepository.GetByIdAsync(request.Id, cancellationToken);
        var orchard = await memberOrchardRepository.GetByPlantIdAsync(request.Id, cancellationToken);

        // A plant in another owner's orchard is reported as not found so its existence is not disclosed.
        if (plant is null || orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(PlantErrors.NotFound(request.Id));
        }

        if (orchard.Status == OrchardStatus.Inactive)
        {
            return Result.Failure(MemberOrchardErrors.OrchardInactive);
        }

        if (plant.IsTerminal)
        {
            return Result.Failure(PlantErrors.CannotChangeTerminalPlant);
        }

        if (!request.ConfirmOpenTasks)
        {
            var openTasks = await plantQueries.GetOpenTasksTargetingPlantAsync(plant.Id, cancellationToken);
            if (openTasks.Count > 0)
            {
                return Result.Failure(new OpenTasksNotConfirmedError(openTasks));
            }
        }

        var oldValues = SerializeStatus(plant.LifecycleStatus, plant.StatusEffectiveDate);

        var endResult = plant.EndPlant(newStatus, effectiveDate, reason, timeProvider.GetVietnamToday());
        if (endResult.IsFailure)
        {
            return endResult;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: plant.Id,
            action: _statusChangeAction,
            changedFields: _changedFields,
            oldValues: oldValues,
            newValues: SerializeStatus(plant.LifecycleStatus, plant.StatusEffectiveDate),
            reason: plant.StatusReason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }

    private static string SerializeStatus(PlantLifecycleStatus status, DateOnly effectiveDate) =>
        JsonSerializer.Serialize(new
        {
            lifecycleStatus = status.ToString(),
            statusEffectiveDate = effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });
}
