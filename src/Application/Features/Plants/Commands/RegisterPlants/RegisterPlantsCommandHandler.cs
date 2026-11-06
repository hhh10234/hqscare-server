using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Plants.Commands.RegisterPlants;

internal sealed class RegisterPlantsCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    IPlantQueries plantQueries,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RegisterPlantsCommand, Result<RegisterPlantsResponseDto>>
{
    public async Task<Result<RegisterPlantsResponseDto>> Handle(
        RegisterPlantsCommand request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 1. Owner & Orchard Existence Check
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<RegisterPlantsResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<RegisterPlantsResponseDto>(MemberOrchardErrors.OrchardInactive);
        }

        // 2. Hierarchy Check (Mode Specific)
        if (request.Mode == RegisterPlantsRegistrationMode.SelectedPositions)
        {
            var positionSummaries = await plantQueries.GetPositionsInOrchardAsync(
                request.OrchardId,
                request.PositionIds!,
                cancellationToken);

            if (positionSummaries.Count != request.PositionIds!.Count)
            {
                var foundIds = positionSummaries.Select(p => p.Id).ToHashSet();
                var missingId = request.PositionIds!.First(id => !foundIds.Contains(id));
                return Result.Failure<RegisterPlantsResponseDto>(PlantPositionErrors.NotFound(missingId));
            }
        }
        else if (request.Mode == RegisterPlantsRegistrationMode.AllEmptyInRow)
        {
            var zoneVertexCount = await zoneRepository.GetVertexCountByIdAsync(
                request.ZoneId!.Value,
                orchard.Id,
                cancellationToken);

            if (!zoneVertexCount.HasValue)
            {
                return Result.Failure<RegisterPlantsResponseDto>(PlantingRowErrors.NotFound(request.RowId!.Value));
            }

            var rowExistsInZone = await plantingRowRepository.ExistsInZoneAsync(
                request.RowId!.Value,
                request.ZoneId!.Value,
                cancellationToken);

            if (!rowExistsInZone)
            {
                return Result.Failure<RegisterPlantsResponseDto>(PlantingRowErrors.NotFound(request.RowId!.Value));
            }
        }

        // 3. Variety Catalog Check
        var varietyStatus = await plantQueries.GetVarietyStatusAsync(request.VarietyId, cancellationToken);
        if (varietyStatus is null)
        {
            return Result.Failure<RegisterPlantsResponseDto>(VarietyErrors.NotFound(request.VarietyId));
        }

        if (varietyStatus == MasterDataStatus.Inactive)
        {
            return Result.Failure<RegisterPlantsResponseDto>(VarietyErrors.Inactive);
        }

        var initialStatus = request.InitialStatus ?? PlantLifecycleStatus.Active;
        var effectiveDate = request.StatusEffectiveDate ?? request.PlantingDate!.Value;
        var today = timeProvider.GetVietnamToday();
        var changedAt = timeProvider.GetUtcNow();

        // 4. Mode Execution
        if (request.Mode == RegisterPlantsRegistrationMode.AllEmptyInRow)
        {
            // Defensive scalar count before candidate hydration
            var totalPositions = await plantQueries.GetTotalPositionCountByRowIdAsync(
                request.OrchardId,
                request.ZoneId!.Value,
                request.RowId!.Value,
                cancellationToken);

            if (totalPositions == 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(PlantErrors.RowHasNoPositions);
            }

            var candidateCount = await plantQueries.GetCandidatePositionCountByRowIdAsync(
                request.OrchardId,
                request.ZoneId!.Value,
                request.RowId!.Value,
                cancellationToken);

            if (candidateCount > 500)
            {
                return Result.Failure<RegisterPlantsResponseDto>(PlantErrors.BatchSizeExceeded);
            }

            if (candidateCount == 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(
                    AllPositionsOccupiedError.ForAllEmpty(request.RowId!.Value, (int)totalPositions));
            }

            // Bounded 501 sentinel probe
            var candidates = await plantQueries.GetRowCandidatePositionsProjectionAsync(
                request.OrchardId,
                request.ZoneId!.Value,
                request.RowId!.Value,
                limit: 501,
                cancellationToken);

            if (candidates.Count > 500)
            {
                return Result.Failure<RegisterPlantsResponseDto>(PlantErrors.BatchSizeExceeded);
            }

            if (candidates.Count == 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(
                    AllPositionsOccupiedError.ForAllEmpty(request.RowId!.Value, (int)totalPositions));
            }

            // History Boundary Policy 2A: Whole-batch 409 if any candidate has prior plant history
            var requiresReplacementIds = candidates
                .Where(c => c.HasAnyHistory)
                .Select(c => c.PositionId)
                .OrderBy(id => id)
                .ToList();

            if (requiresReplacementIds.Count > 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(
                    new PositionRequiresReplacementError(requiresReplacementIds));
            }

            // All candidates are never-used positions; register plants sorted by PositionId
            var targetPositionIds = candidates.Select(c => c.PositionId).OrderBy(id => id).ToList();
            var registeredPlantIds = new List<Guid>(targetPositionIds.Count);
            var registeredPositionIds = new List<Guid>(targetPositionIds.Count);

            foreach (var posId in targetPositionIds)
            {
                var plantResult = initialStatus == PlantLifecycleStatus.Active
                    ? Plant.Create(posId, request.VarietyId, request.PlantingDate!.Value, today, request.Notes)
                    : Plant.CreateHistorical(posId, request.VarietyId, request.PlantingDate!.Value, initialStatus, effectiveDate, today, request.StatusReason, request.Notes);

                if (plantResult.IsFailure)
                {
                    return Result.Failure<RegisterPlantsResponseDto>(plantResult.Error);
                }

                var plant = plantResult.Value;
                await plantRepository.AddAsync(plant, cancellationToken);

                var history = PlantChangeHistory.InitialRegistration(plant, currentUser.Id, changedAt);
                await changeHistoryRepository.AddAsync(history, cancellationToken);

                registeredPlantIds.Add(plant.Id);
                registeredPositionIds.Add(posId);
            }

            return Result.Success(new RegisterPlantsResponseDto(
                RegisteredCount: registeredPositionIds.Count,
                RegisteredPlantIds: registeredPlantIds,
                RegisteredPositionIds: registeredPositionIds,
                SkippedOccupiedCount: 0,
                SkippedOccupiedPositionIds: []));
        }
        else
        {
            // SelectedPositions Mode
            var classifications = await plantQueries.GetPositionClassificationAsync(
                request.OrchardId,
                request.PositionIds!,
                cancellationToken);

            // History Boundary Policy 2A: Whole-batch 409 if any position had a prior plant
            var requiresReplacementIds = classifications
                .Where(c => !c.IsOccupied && c.HasAnyHistory)
                .Select(c => c.PositionId)
                .OrderBy(id => id)
                .ToList();

            if (requiresReplacementIds.Count > 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(
                    new PositionRequiresReplacementError(requiresReplacementIds));
            }

            var occupiedPositions = classifications.Where(c => c.IsOccupied).OrderBy(c => c.PositionId).ToList();
            var unoccupiedPositions = classifications.Where(c => !c.IsOccupied).OrderBy(c => c.PositionId).ToList();

            // All occupied check
            if (unoccupiedPositions.Count == 0)
            {
                return Result.Failure<RegisterPlantsResponseDto>(
                    AllPositionsOccupiedError.ForSelected(occupiedPositions.Select(c => c.PositionId).ToList()));
            }

            // Mixed Occupancy & Confirmation Flow
            if (occupiedPositions.Count > 0 && !request.ConfirmRemaining)
            {
                var token = PlantRegistrationSnapshotHelper.ComputeToken(
                    request.OrchardId,
                    request.Mode,
                    request.ZoneId,
                    request.RowId,
                    request.VarietyId,
                    request.PlantingDate!.Value,
                    initialStatus,
                    effectiveDate,
                    request.StatusReason,
                    request.Notes,
                    classifications);

                return Result.Failure<RegisterPlantsResponseDto>(
                    new OccupiedPositionsConfirmationRequiredError(
                        occupiedPositionIds: occupiedPositions.Select(p => p.PositionId).ToList(),
                        remainingEmptyCount: unoccupiedPositions.Count,
                        confirmationSnapshotToken: token));
            }

            // If ConfirmRemaining is true, verify live snapshot token before any writes
            if (request.ConfirmRemaining)
            {
                var expectedToken = PlantRegistrationSnapshotHelper.ComputeToken(
                    request.OrchardId,
                    request.Mode,
                    request.ZoneId,
                    request.RowId,
                    request.VarietyId,
                    request.PlantingDate!.Value,
                    initialStatus,
                    effectiveDate,
                    request.StatusReason,
                    request.Notes,
                    classifications);

                if (!string.Equals(request.ConfirmationSnapshotToken, expectedToken, StringComparison.Ordinal))
                {
                    return Result.Failure<RegisterPlantsResponseDto>(new StaleConfirmationSnapshotError());
                }
            }

            // Register plants for unoccupied positions sorted by PositionId
            var targetPositionIds = unoccupiedPositions.Select(c => c.PositionId).OrderBy(id => id).ToList();
            var registeredPlantIds = new List<Guid>(targetPositionIds.Count);
            var registeredPositionIds = new List<Guid>(targetPositionIds.Count);

            foreach (var posId in targetPositionIds)
            {
                var plantResult = initialStatus == PlantLifecycleStatus.Active
                    ? Plant.Create(posId, request.VarietyId, request.PlantingDate!.Value, today, request.Notes)
                    : Plant.CreateHistorical(posId, request.VarietyId, request.PlantingDate!.Value, initialStatus, effectiveDate, today, request.StatusReason, request.Notes);

                if (plantResult.IsFailure)
                {
                    return Result.Failure<RegisterPlantsResponseDto>(plantResult.Error);
                }

                var plant = plantResult.Value;
                await plantRepository.AddAsync(plant, cancellationToken);

                var history = PlantChangeHistory.InitialRegistration(plant, currentUser.Id, changedAt);
                await changeHistoryRepository.AddAsync(history, cancellationToken);

                registeredPlantIds.Add(plant.Id);
                registeredPositionIds.Add(posId);
            }

            var skippedOccupiedPositionIds = occupiedPositions.Select(p => p.PositionId).ToList();

            return Result.Success(new RegisterPlantsResponseDto(
                RegisteredCount: registeredPositionIds.Count,
                RegisteredPlantIds: registeredPlantIds,
                RegisteredPositionIds: registeredPositionIds,
                SkippedOccupiedCount: skippedOccupiedPositionIds.Count,
                SkippedOccupiedPositionIds: skippedOccupiedPositionIds));
        }
    }
}
