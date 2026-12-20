using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Plants.Common;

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

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion)
            || !plant.RowVersion.SequenceEqual(rowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        plantRepository.SetOriginalRowVersion(plant, rowVersion);

        // The version covers every open task, so a task created or closed after the warning changes it and must be confirmed again.
        var openTasks = await plantQueries.GetOpenTasksSnapshotAsync(plant.Id, cancellationToken);
        if (openTasks.OpenTaskCount > 0
            && !string.Equals(openTasks.Version, request.ConfirmedOpenTasksVersion, StringComparison.Ordinal))
        {
            return Result.Failure(new OpenTasksNotConfirmedError(openTasks));
        }

        var oldValues = PlantChangeHistory.SerializeStatus(plant.LifecycleStatus, plant.StatusEffectiveDate);

        var endResult = plant.EndPlant(newStatus, effectiveDate, reason, timeProvider.GetVietnamToday());
        if (endResult.IsFailure)
        {
            return endResult;
        }

        var history = PlantChangeHistory.StatusChange(plant, oldValues, currentUser.Id, timeProvider.GetUtcNow());
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}
