using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;

internal sealed class DeleteOrchardLayoutVersionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardLayoutVersionRepository layoutVersionRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<DeleteOrchardLayoutVersionCommand, Result>
{
    public async Task<Result> Handle(
        DeleteOrchardLayoutVersionCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var version = await layoutVersionRepository.GetByIdAsync(orchard.Id, request.VersionId, ct);
        if (version is null)
        {
            return Result.Failure(OrchardLayoutVersionErrors.NotFound(request.VersionId));
        }

        var canDelete = version.CanDelete();
        if (canDelete.IsFailure)
        {
            return Result.Failure(canDelete.Error);
        }

        var oldValues = JsonSerializer.Serialize(new
        {
            version.VersionNumber,
            version.VersionName,
            version.SourceType
        });

        layoutVersionRepository.Remove(version);

        await changeHistoryRepository.AddAsync(
            ChangeHistory.Create(
                entityType: "OrchardLayoutVersion",
                entityId: version.Id,
                action: "Delete",
                changedFields: "VersionNumber,VersionName,SourceType",
                oldValues: oldValues,
                newValues: null,
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: timeProvider.GetUtcNow()),
            ct);

        return Result.Success();
    }
}
