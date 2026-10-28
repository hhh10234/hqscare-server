using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVarietyStatus;

internal sealed class UpdateVarietyStatusCommandHandler(
    IVarietyRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<UpdateVarietyStatusCommand, Result>
{
    public async Task<Result> Handle(UpdateVarietyStatusCommand request, CancellationToken cancellationToken)
    {
        var active = request.IsActive ?? throw new InvalidOperationException("Active status is required.");
        var variety = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (variety is null)
        {
            return Result.Failure(VarietyErrors.NotFound(request.Id));
        }

        if (!variety.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var previous = variety.Status;
        var transition = active ? variety.Activate() : variety.Retire();
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(Variety), entityId: variety.Id, action: "StatusChange",
            changedFields: nameof(Variety.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previous.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = variety.Status.ToString() }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
