using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateZone;

internal sealed class UpdateZoneCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateZoneCommand, Result<ZoneResponse>>
{
    public async Task<Result<ZoneResponse>> Handle(
        UpdateZoneCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ZoneResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (orchard.Boundary is null)
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.OrchardBoundaryRequired);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure<ZoneResponse>(Error.Validation(ZoneValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        zoneRepository.SetOriginalRowVersion(zone, rowVersionBytes);

        if (!GeoJsonPolygonParser.TryParse(request.ZonePolygon, out var newPolygon))
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.InvalidGeometry);
        }

        var withinResult = Zone.ValidateWithinOrchard(newPolygon, orchard.Boundary);
        if (withinResult.IsFailure)
        {
            return Result.Failure<ZoneResponse>(withinResult.Error);
        }

        var existingZones = await zoneRepository.GetByMemberOrchardIdAsync(orchard.Id, ct);
        var otherZones = existingZones.Where(z => z.Id != zone.Id).Select(z => z.ZonePolygon);
        var overlapResult = Zone.ValidateNoOverlap(newPolygon, otherZones);
        if (overlapResult.IsFailure)
        {
            return Result.Failure<ZoneResponse>(overlapResult.Error);
        }

        var oldValues = JsonSerializer.Serialize(new
        {
            zone.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon)
        });

        zone.UpdateDetails(request.ZoneName);

        var updatePolyResult = zone.UpdatePolygon(newPolygon);
        if (updatePolyResult.IsFailure)
        {
            return Result.Failure<ZoneResponse>(updatePolyResult.Error);
        }

        var newValues = JsonSerializer.Serialize(new
        {
            zone.ZoneName,
            ZonePolygon = request.ZonePolygon
        });

        var history = ChangeHistory.Create(
            entityType: "Zone",
            entityId: zone.Id,
            action: "Update",
            changedFields: "ZoneName,ZonePolygon",
            oldValues: oldValues,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new ZoneResponse(
            zone.Id,
            zone.MemberOrchardId,
            zone.ZoneName,
            request.ZonePolygon,
            () => RowVersionHelper.ToBase64(zone.RowVersion)));
    }
}
