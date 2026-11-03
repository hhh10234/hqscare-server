using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;

internal sealed class UpdateFruitTypeStatusCommandHandler(
    IFruitTypeRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<UpdateFruitTypeStatusCommand, Result>
{
    public async Task<Result> Handle(UpdateFruitTypeStatusCommand request, CancellationToken cancellationToken)
    {
        var active = request.IsActive ?? throw new InvalidOperationException("Active status is required.");
        var fruitType = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (fruitType is null)
        {
            return Result.Failure(FruitTypeErrors.NotFound(request.Id));
        }

        if (!fruitType.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var previous = fruitType.Status;
        var transition = active ? fruitType.Activate() : fruitType.Retire();
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(FruitType), entityId: fruitType.Id, action: "StatusChange",
            changedFields: nameof(FruitType.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previous.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = fruitType.Status.ToString() }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
