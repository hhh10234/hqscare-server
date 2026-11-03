using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;

internal sealed class UpdateMemberOrchardStatusCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateMemberOrchardStatusCommand, Result>
{
    public async Task<Result> Handle(
        UpdateMemberOrchardStatusCommand request, CancellationToken cancellationToken)
    {
        var isActive = request.IsActive
            ?? throw new InvalidOperationException("Active status is required.");
        var orchard = await orchardRepository.GetForUpdateAsync(
            request.Id, request.RowVersion, cancellationToken);
        if (orchard is null)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.Id));
        }

        if (!orchard.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var previousStatus = orchard.Status;
        var transition = isActive ? orchard.Activate() : orchard.Deactivate(request.Reason);
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(MemberOrchard),
            entityId: orchard.Id,
            action: "StatusChange",
            changedFields: nameof(MemberOrchard.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previousStatus.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = orchard.Status.ToString() }),
            reason: request.Reason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
