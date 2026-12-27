using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.DeleteVarietyLifecycleDraft;

internal sealed class DeleteVarietyLifecycleDraftCommandHandler(
    IVarietyLifecycleRepository lifecycles, IChangeHistoryRepository history,
    ICurrentUser user, TimeProvider clock, IClientIpProvider ip,
    IProtocolOrchardScopeRepository? scopes = null)
    : IRequestHandler<DeleteVarietyLifecycleDraftCommand, Result>
{
    public async Task<Result> Handle(DeleteVarietyLifecycleDraftCommand command, CancellationToken ct)
    {
        var lifecycle = await lifecycles.GetByIdAsync(command.Id, ct);
        if (lifecycle is null)
        {
            return Result.Failure(VarietyLifecycleErrors.NotFound(command.Id));
        }

        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !lifecycle.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (lifecycle.Status != ProtocolLifecycleStatus.Draft || lifecycle.IsCurrent
            || await lifecycles.HasBusinessReferencesAsync(lifecycle.Id, ct))
        {
            return Result.Failure(VarietyLifecycleErrors.DraftDeletionNotAllowed);
        }

        var before = JsonSerializer.Serialize(new { lifecycle.ProtocolCode, lifecycle.ProtocolName,
            lifecycle.VarietyId, lifecycle.Version, lifecycle.Status });
        await history.AddAsync(ChangeHistory.Create(nameof(VarietyLifecycle), lifecycle.Id, "Delete", null,
            before, null, reason: null, changedBy: user.Id, actorType: ActorType.User,
            changedAt: clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        lifecycles.SetOriginalRowVersion(lifecycle, version);
        if (scopes is not null)
        {
            scopes.RemoveDraftScopes(lifecycle.Id, await scopes.LoadAsync(lifecycle.VarietyId, ct));
        }

        lifecycles.RemoveDraft(lifecycle);
        return Result.Success();
    }
}
