using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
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
    IZoneLegacyCodes legacyCodes,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    Func<Guid>? candidateGuidProvider = null)
    : IRequestHandler<CreateZoneCommand, Result<ZoneDto>>
{
    internal const int MaxCodeAllocationAttempts = 5;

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

        string normalizedCode;
        if (request.ZoneCode is not null)
        {
            normalizedCode = LegacyCatalogCode.Normalize(request.ZoneCode);
            if (await legacyCodes.ExistsByCodeAsync(orchard.Id, normalizedCode, ct))
            {
                return Result.Failure<ZoneDto>(ZoneErrors.ZoneCodeAlreadyExists);
            }
        }
        else
        {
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
                return Result.Failure<ZoneDto>(ZoneErrors.ZoneCodeAllocationFailed);
            }

            normalizedCode = allocatedCode;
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

        var zone = Zone.Create(orchard.Id, request.ZoneName, polygon);
        await legacyCodes.AddAsync(zone, normalizedCode, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            ZoneCode = normalizedCode,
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
            normalizedCode,
            zone.ZoneName,
            request.ZonePolygon,
            () => RowVersionHelper.ToBase64(zone.RowVersion)));
    }
}
