using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;

internal sealed class ConfigureOrchardBoundaryCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ConfigureOrchardBoundaryCommand, Result<BoundaryResponse>>
{
    public async Task<Result<BoundaryResponse>> Handle(
        ConfigureOrchardBoundaryCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.BoundaryRequiresActiveOrchard);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure<BoundaryResponse>(Error.Validation(MemberOrchardValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        memberOrchardRepository.SetOriginalRowVersion(orchard, rowVersionBytes);

        if (!GeoJsonPolygonParser.TryParse(request.Boundary, out var newBoundary))
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        var existingZones = await zoneRepository.GetByMemberOrchardIdAsync(orchard.Id, ct);
        var coverResult = MemberOrchard.ValidateCoversAllZones(newBoundary, existingZones.Select(z => z.ZonePolygon));
        if (coverResult.IsFailure)
        {
            return Result.Failure<BoundaryResponse>(coverResult.Error);
        }

        if (await memberOrchardRepository.HasConflictingBoundaryAsync(orchard.Id, newBoundary, ct))
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.BoundaryOverlapsAnotherOrchard);
        }

        var oldBoundaryDto = GeoJsonPolygonParser.FromPolygon(orchard.Boundary);
        var oldValuesJson = oldBoundaryDto is not null ? JsonSerializer.Serialize(oldBoundaryDto) : null;
        var newValuesJson = JsonSerializer.Serialize(request.Boundary);

        var updateResult = orchard.UpdateBoundary(newBoundary);
        if (updateResult.IsFailure)
        {
            return Result.Failure<BoundaryResponse>(updateResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: "MemberOrchard",
            entityId: orchard.Id,
            action: "Update",
            changedFields: "Boundary",
            oldValues: oldValuesJson,
            newValues: newValuesJson,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new BoundaryResponse(
            orchard.Id,
            GeoJsonPolygonParser.ToGeoJson(newBoundary),
            () => RowVersionHelper.ToBase64(orchard.RowVersion)));
    }
}
