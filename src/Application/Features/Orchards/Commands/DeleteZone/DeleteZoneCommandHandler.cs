using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteZone;

internal sealed class DeleteZoneCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<DeleteZoneCommand, Result>
{
    public async Task<Result> Handle(
        DeleteZoneCommand request,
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

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure(Error.Validation(ZoneValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        zoneRepository.SetOriginalRowVersion(zone, rowVersionBytes);

        var canDeleteResult = zone.CanDelete();
        if (canDeleteResult.IsFailure)
        {
            return Result.Failure(canDeleteResult.Error);
        }

        var hasHistory = await zoneRepository.HasAssociatedHistoryAsync(zone.Id, ct);
        if (hasHistory)
        {
            return Result.Failure(ZoneErrors.CannotDeleteWithHistory);
        }

        zoneRepository.Remove(zone);

        var history = ChangeHistory.Create(
            entityType: "Zone",
            entityId: zone.Id,
            action: "Delete",
            changedFields: null,
            oldValues: null,
            newValues: null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success();
    }
}
