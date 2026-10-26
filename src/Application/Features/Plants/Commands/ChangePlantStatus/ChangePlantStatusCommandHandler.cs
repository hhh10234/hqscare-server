using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

internal sealed class ChangePlantStatusCommandHandler(
    IPlantRepository plantRepository,
    ICareTaskQueries careTaskQueries,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ChangePlantStatusCommand, Result>
{
    private const string HistoryEntityType = nameof(Plant);
    private const string HistoryAction = "StatusChange";
    private const string HistoryChangedFields = "LifecycleStatus,StatusEffectiveDate,StatusReason";

    public async Task<Result> Handle(ChangePlantStatusCommand request, CancellationToken cancellationToken)
    {
        var status = request.Status ?? throw new InvalidOperationException("Plant status is required.");
        var effectiveDate = request.EffectiveDate ?? throw new InvalidOperationException("Status effective date is required.");
        var reason = request.Reason ?? throw new InvalidOperationException("Status change reason is required.");

        // A plant of another owner's orchard is reported exactly like a missing one, so plant IDs cannot be probed.
        var plant = await plantRepository.GetOwnedByIdAsync(request.PlantId, currentUser.Id, cancellationToken);
        if (plant is null)
        {
            return Result.Failure(PlantErrors.NotFound(request.PlantId));
        }

        var openTasks = await careTaskQueries.GetOpenTasksForPlantAsync(plant.Id, cancellationToken);
        if (openTasks.Count > 0 && !request.ConfirmOpenTasks)
        {
            return Result.Failure(new OpenTasksNotConfirmedError(openTasks));
        }

        var previousValues = SerializeStatus(plant);

        var result = plant.ChangeStatus(status, effectiveDate, reason, VietnamTime.GetToday(timeProvider));
        if (result.IsFailure)
        {
            return result;
        }

        // GBR-13: the previous status is kept in ChangeHistory, saved in the same transaction as the plant (ADR-021).
        var history = ChangeHistory.Create(
            HistoryEntityType,
            plant.Id,
            HistoryAction,
            HistoryChangedFields,
            previousValues,
            SerializeStatus(plant),
            plant.StatusReason,
            currentUser.Id,
            ActorType.User,
            timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }

    private static string SerializeStatus(Plant plant) =>
        JsonSerializer.Serialize(new
        {
            LifecycleStatus = plant.LifecycleStatus.ToString(),
            plant.StatusEffectiveDate,
            plant.StatusReason,
        });
}
