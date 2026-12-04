using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;

internal sealed class DeletePlantingRowCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
#if !NAME_KEY_DROP
    IPlantingRowLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<DeletePlantingRowCommand, Result>
{
    public async Task<Result> Handle(
        DeletePlantingRowCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(ZoneErrors.NotFound(request.ZoneId));
        }

        var row = await plantingRowRepository.GetByIdAsync(request.RowId, ct);
        if (row is null || row.ZoneId != zone.Id)
        {
            return Result.Failure(PlantingRowErrors.NotFound(request.RowId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure(Error.Validation(PlantingRowValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        plantingRowRepository.SetOriginalRowVersion(row, rowVersionBytes);

        var canDeleteResult = row.CanDelete();
        if (canDeleteResult.IsFailure)
        {
            return Result.Failure(canDeleteResult.Error);
        }

        var hasHistory = await plantingRowRepository.HasAssociatedHistoryAsync(row.Id, ct);
        if (hasHistory)
        {
            return Result.Failure(PlantingRowErrors.CannotDeleteWithHistory);
        }

#if NAME_KEY_DROP
        var oldValues = JsonSerializer.Serialize(new
        {
            row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)
        });

        plantingRowRepository.Remove(row);

        var history = ChangeHistory.Create(
            entityType: "PlantingRow",
            entityId: row.Id,
            action: "Delete",
            changedFields: "RowName,RowLineGeometry",
            oldValues: oldValues,
            newValues: null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());
#else
        var oldValues = JsonSerializer.Serialize(new
        {
            RowCode = legacyCodes.GetTrackedCode(row),
            row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)
        });

        plantingRowRepository.Remove(row);

        var history = ChangeHistory.Create(
            entityType: "PlantingRow",
            entityId: row.Id,
            action: "Delete",
            changedFields: "RowCode,RowName,RowLineGeometry",
            oldValues: oldValues,
            newValues: null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());
#endif

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success();
    }
}
