using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.CreateZone;

internal sealed class CreateZoneCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CreateZoneCommand, Result<ZoneDto>>
{
    public async Task<Result<ZoneDto>> Handle(
        CreateZoneCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ZoneDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Boundary is null)
        {
            return Result.Failure<ZoneDto>(ZoneErrors.OrchardBoundaryRequired);
        }

        var normalizedCode = Zone.NormalizeCode(request.ZoneCode);
        if (await zoneRepository.ExistsByCodeAsync(orchard.Id, normalizedCode, ct))
        {
            return Result.Failure<ZoneDto>(ZoneErrors.ZoneCodeAlreadyExists);
        }

        if (!GeoJsonPolygonParser.TryParse(request.ZonePolygon, out var polygon))
        {
            return Result.Failure<ZoneDto>(ZoneErrors.InvalidGeometry);
        }

        var withinResult = Zone.ValidateWithinOrchard(polygon, orchard.Boundary);
        if (withinResult.IsFailure)
        {
            return Result.Failure<ZoneDto>(withinResult.Error);
        }

        var existingZones = await zoneRepository.GetByMemberOrchardIdAsync(orchard.Id, ct);
        var overlapResult = Zone.ValidateNoOverlap(polygon, existingZones.Select(z => z.ZonePolygon));
        if (overlapResult.IsFailure)
        {
            return Result.Failure<ZoneDto>(overlapResult.Error);
        }

        var zone = Zone.Create(orchard.Id, request.ZoneCode, request.ZoneName, polygon);
        await zoneRepository.AddAsync(zone, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            zone.ZoneCode,
            zone.ZoneName,
            ZonePolygon = request.ZonePolygon
        });

        var history = ChangeHistory.Create(
            entityType: "Zone",
            entityId: zone.Id,
            action: "Create",
            changedFields: "ZoneCode,ZoneName,ZonePolygon",
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new ZoneDto(
            zone.Id,
            zone.MemberOrchardId,
            zone.ZoneCode,
            zone.ZoneName,
            request.ZonePolygon,
            () => RowVersionHelper.ToBase64(zone.RowVersion)));
    }
}
