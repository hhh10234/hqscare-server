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

namespace HQSCare.Application.Features.Orchards.Commands.CreateZone;

internal sealed class CreateZoneCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
#if !NAME_KEY_DROP
    IZoneLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
#if NAME_KEY_DROP
    TimeProvider timeProvider)
#else
    TimeProvider timeProvider,
    Func<Guid>? candidateGuidProvider = null)
#endif
    : IRequestHandler<CreateZoneCommand, Result<ZoneResponse>>
{
#if !NAME_KEY_DROP
    internal const int MaxCodeAllocationAttempts = 5;
#endif

    public async Task<Result<ZoneResponse>> Handle(
        CreateZoneCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ZoneResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Boundary is null)
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.OrchardBoundaryRequired);
        }

#if !NAME_KEY_DROP
        var nextGuid = candidateGuidProvider ?? Guid.NewGuid;
        string? allocatedCode = null;
        for (var attempt = 0; attempt < MaxCodeAllocationAttempts; attempt++)
        {
            var candidate = $"ZN-{nextGuid():N}".ToUpperInvariant();
            if (!await legacyCodes.ExistsByCodeAsync(orchard.Id, candidate, ct))
            {
                allocatedCode = candidate;
                break;
            }
        }

        if (allocatedCode is null)
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.ZoneCodeAllocationFailed);
        }
#endif

        if (!GeoJsonPolygonParser.TryParse(request.ZonePolygon, out var polygon))
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.InvalidGeometry);
        }

        var withinResult = Zone.ValidateWithinOrchard(polygon, orchard.Boundary);
        if (withinResult.IsFailure)
        {
            return Result.Failure<ZoneResponse>(withinResult.Error);
        }

        var existingZones = await zoneRepository.GetByMemberOrchardIdAsync(orchard.Id, ct);
        var overlapResult = Zone.ValidateNoOverlap(polygon, existingZones.Select(z => z.ZonePolygon));
        if (overlapResult.IsFailure)
        {
            return Result.Failure<ZoneResponse>(overlapResult.Error);
        }

        var zone = Zone.Create(orchard.Id, request.ZoneName, polygon);
#if NAME_KEY_DROP
        await zoneRepository.AddAsync(zone, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            zone.ZoneName,
            ZonePolygon = request.ZonePolygon
        });

        var history = ChangeHistory.Create(
            entityType: "Zone",
            entityId: zone.Id,
            action: "Create",
            changedFields: "ZoneName,ZonePolygon",
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());
#else
        await legacyCodes.AddAsync(zone, allocatedCode, codeWasSupplied: false, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            ZoneCode = allocatedCode,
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
#endif

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new ZoneResponse(
            zone.Id,
            zone.MemberOrchardId,
            zone.ZoneName,
            request.ZonePolygon,
            () => RowVersionHelper.ToBase64(zone.RowVersion)));
    }
}
