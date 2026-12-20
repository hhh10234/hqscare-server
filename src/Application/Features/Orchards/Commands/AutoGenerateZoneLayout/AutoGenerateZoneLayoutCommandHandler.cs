using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.AutoGenerateZoneLayout;

internal sealed class AutoGenerateZoneLayoutCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
#if !NAME_KEY_DROP
    IPlantingRowLegacyCodes legacyCodes,
#endif
    IPlantPositionRepository plantPositionRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<AutoGenerateZoneLayoutCommand, Result<AutoGenerateZoneLayoutResponse>>
{
    public async Task<Result<AutoGenerateZoneLayoutResponse>> Handle(
        AutoGenerateZoneLayoutCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (!RowVersionHelper.TryParse(request.ZoneRowVersion, out var zoneRowVersionBytes))
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(
                Error.Validation(PlantingRowValidationCodes.ZoneRowVersionInvalidFormat, "Invalid zone row version format."));
        }

        if (!zone.RowVersion.SequenceEqual(zoneRowVersionBytes))
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(CommonErrors.ConcurrencyConflict);
        }

        zoneRepository.SetOriginalRowVersion(zone, zoneRowVersionBytes);

        var existingRows = await plantingRowRepository.GetByZoneIdAsync(zone.Id, ct);
        if (existingRows.Count > 0)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.AlreadyHasPlantingRows);
        }

        var calcResult = ZoneAutoLayoutCalculator.Calculate(zone.ZonePolygon, request, ct);
        if (calcResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(calcResult.Error);
        }

        var specs = calcResult.Value.Rows
            .Select(r => new ZoneRowPersistSpec(
                r.RowName,
                r.RowLineGeometry,
                r.Positions.Select((pt, index) => (index + 1, pt)).ToList()))
            .ToList();

        var persistResult = await ZoneRowLayoutPersistenceHelper.PersistRowsAndPositionsAsync(
            zone,
            specs,
#if !NAME_KEY_DROP
            legacyCodes,
#endif
            plantingRowRepository,
            plantPositionRepository,
            changeHistoryRepository,
            currentUser.Id,
            timeProvider.GetUtcNow(),
            ct);

        if (persistResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(persistResult.Error);
        }

        var (createdRows, totalPositions) = persistResult.Value;
        return Result.Success(new AutoGenerateZoneLayoutResponse(
            zone.Id,
            () => RowVersionHelper.ToBase64(zone.RowVersion),
            createdRows.Count,
            totalPositions,
            createdRows));
    }
}
