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

namespace HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;

internal sealed class UpdatePlantInformationCommandHandler(
    IPlantRepository plantRepository,
    IMemberOrchardRepository orchardRepository,
    IPlantQueries queries,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider timeProvider)
    : IRequestHandler<UpdatePlantInformationCommand, Result<PlantInformationResponse>>
{
    public async Task<Result<PlantInformationResponse>> Handle(UpdatePlantInformationCommand request, CancellationToken cancellationToken)
    {
        var plant = await plantRepository.GetByIdAsync(request.Id, cancellationToken);
        var orchard = await orchardRepository.GetByPlantIdAsync(request.Id, cancellationToken);
        if (plant is null || orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PlantInformationResponse>(PlantErrors.NotFound(request.Id));
        }

        if (orchard.Status == OrchardStatus.Inactive)
        {
            return Result.Failure<PlantInformationResponse>(MemberOrchardErrors.OrchardInactive);
        }

        if (plant.LifecycleStatus != PlantLifecycleStatus.Active)
        {
            return Result.Failure<PlantInformationResponse>(PlantErrors.CannotChangeTerminalPlant);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalVersion)
            || !plant.RowVersion.AsSpan().SequenceEqual(originalVersion))
        {
            return Result.Failure<PlantInformationResponse>(CommonErrors.ConcurrencyConflict);
        }

        var varietyId = request.VarietyId!.Value;
        var plantingDate = request.PlantingDate!.Value;
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (plant.VarietyId == varietyId && plant.PlantingDate == plantingDate
            && string.Equals(plant.Notes, notes, StringComparison.Ordinal))
        {
            return Result.Success(Snapshot(plant));
        }

        if (varietyId != plant.VarietyId)
        {
            var status = await queries.GetVarietyStatusAsync(varietyId, cancellationToken);
            if (status is null)
            {
                return Result.Failure<PlantInformationResponse>(VarietyErrors.NotFound(varietyId));
            }

            if (status != MasterDataStatus.Active)
            {
                return Result.Failure<PlantInformationResponse>(VarietyErrors.Inactive);
            }
        }

        DateOnly? predecessorDate = null;
        if (plant.ReplacesPlantId is Guid predecessorId)
        {
            var predecessor = await plantRepository.GetByIdAsync(predecessorId, cancellationToken);
            if (predecessor is null || predecessor.Id == plant.Id
                || predecessor.PlantPositionId != plant.PlantPositionId || !predecessor.IsTerminal)
            {
                throw new InvalidOperationException("The replacement plant has an inconsistent predecessor.");
            }

            predecessorDate = predecessor.StatusEffectiveDate;
        }

        var oldVariety = plant.VarietyId;
        var oldDate = plant.PlantingDate;
        var oldNotes = plant.Notes;
        var oldEffectiveDate = plant.StatusEffectiveDate;
        var updated = plant.UpdateInformation(varietyId, plantingDate, notes, timeProvider.GetVietnamToday(), predecessorDate);
        if (updated.IsFailure)
        {
            return Result.Failure<PlantInformationResponse>(updated.Error);
        }

        plantRepository.SetOriginalRowVersion(plant, originalVersion);
        var history = PlantChangeHistory.InformationUpdate(plant, oldVariety, oldDate, oldNotes, oldEffectiveDate,
            currentUser.Id, timeProvider.GetUtcNow(), AuditClientIpNormalizer.Normalize(clientIpProvider.ClientIp));
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(Snapshot(plant));
    }

    private static PlantInformationResponse Snapshot(Plant plant) => new(() => Convert.ToBase64String(plant.RowVersion))
    {
        Id = plant.Id,
        PlantPositionId = plant.PlantPositionId,
        VarietyId = plant.VarietyId,
        PlantingDate = plant.PlantingDate,
        Notes = plant.Notes,
        LifecycleStatus = plant.LifecycleStatus,
        StatusEffectiveDate = plant.StatusEffectiveDate,
        StatusReason = plant.StatusReason,
        ReplacesPlantId = plant.ReplacesPlantId,
    };
}
