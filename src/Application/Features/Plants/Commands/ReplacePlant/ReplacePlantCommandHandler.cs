using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.Features.Plants.Commands.ReplacePlant;

internal sealed class ReplacePlantCommandHandler(
    IPlantRepository plantRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IPlantQueries plantQueries,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ReplacePlantCommand, Result<ReplacePlantResponse>>
{
    public async Task<Result<ReplacePlantResponse>> Handle(ReplacePlantCommand request, CancellationToken cancellationToken)
    {
        var plantingDate = request.PlantingDate ?? throw new InvalidOperationException("Planting date is required.");

        var orchard = await memberOrchardRepository.GetByPlantPositionIdAsync(request.PlantPositionId, cancellationToken);

        // A position in another owner's orchard is reported as not found so its existence is not disclosed.
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ReplacePlantResponse>(PlantPositionErrors.NotFound(request.PlantPositionId));
        }

        if (orchard.Status == OrchardStatus.Inactive)
        {
            return Result.Failure<ReplacePlantResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var oldPlant = await plantRepository.GetLatestByPositionIdAsync(request.PlantPositionId, cancellationToken);
        if (oldPlant is null)
        {
            return Result.Failure<ReplacePlantResponse>(PlantErrors.NoPlantToReplace);
        }

        // The request names the active plant the user saw (null when they saw none); any other plant now at the position
        // means the page is stale, so the user must reload and confirm again instead of ending a plant they never saw.
        var expectedCurrentPlantId = oldPlant.LifecycleStatus == PlantLifecycleStatus.Active ? oldPlant.Id : (Guid?)null;
        if (request.CurrentPlantId != expectedCurrentPlantId)
        {
            return Result.Failure<ReplacePlantResponse>(PlantErrors.CurrentPlantChanged);
        }

        if (oldPlant.LifecycleStatus == PlantLifecycleStatus.Active)
        {
            if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion)
                || !oldPlant.RowVersion.SequenceEqual(rowVersion))
            {
                return Result.Failure<ReplacePlantResponse>(CommonErrors.ConcurrencyConflict);
            }

            plantRepository.SetOriginalRowVersion(oldPlant, rowVersion);
        }

        var varietyStatus = await plantQueries.GetVarietyStatusAsync(request.VarietyId, cancellationToken);
        if (varietyStatus is null)
        {
            return Result.Failure<ReplacePlantResponse>(VarietyErrors.NotFound(request.VarietyId));
        }

        if (varietyStatus == MasterDataStatus.Inactive)
        {
            return Result.Failure<ReplacePlantResponse>(VarietyErrors.Inactive);
        }

        // Replacing an active plant ends it, so it needs the same open-task confirmation as UC-039.
        if (oldPlant.LifecycleStatus == PlantLifecycleStatus.Active)
        {
            var openTasks = await plantQueries.GetOpenTasksSnapshotAsync(oldPlant.Id, cancellationToken);
            if (openTasks.OpenTaskCount > 0
                && !string.Equals(openTasks.Version, request.ConfirmedOpenTasksVersion, StringComparison.Ordinal))
            {
                return Result.Failure<ReplacePlantResponse>(new OpenTasksNotConfirmedError(openTasks));
            }
        }

        var oldValues = PlantChangeHistory.SerializeStatus(oldPlant.LifecycleStatus, oldPlant.StatusEffectiveDate);

        var replaceResult = Plant.ReplacePlant(
            oldPlant,
            request.VarietyId,
            plantingDate,
            timeProvider.GetVietnamToday(),
            PlantLifecycleStatus.Removed,
            request.Reason);
        if (replaceResult.IsFailure)
        {
            return Result.Failure<ReplacePlantResponse>(replaceResult.Error);
        }

        var (endedOldPlant, newPlant) = replaceResult.Value;
        await plantRepository.AddAsync(newPlant, cancellationToken);

        var changedAt = timeProvider.GetUtcNow();
        if (endedOldPlant is not null)
        {
            var statusChange = PlantChangeHistory.StatusChange(endedOldPlant, oldValues, currentUser.Id, changedAt);
            await changeHistoryRepository.AddAsync(statusChange, cancellationToken);
        }

        var replacement = PlantChangeHistory.Replacement(newPlant, endedOldPlant?.StatusReason, currentUser.Id, changedAt);
        await changeHistoryRepository.AddAsync(replacement, cancellationToken);

        return Result.Success(new ReplacePlantResponse(newPlant.Id));
    }
}
