using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;

internal sealed class UpdateFruitTypeCommandHandler(
    IFruitTypeRepository repository,
#if !NAME_KEY_DROP
    IFruitTypeLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<UpdateFruitTypeCommand, Result>
{
    public async Task<Result> Handle(UpdateFruitTypeCommand request, CancellationToken cancellationToken)
    {
        var fruitType = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (fruitType is null)
        {
            return Result.Failure(FruitTypeErrors.NotFound(request.Id));
        }

        if (!fruitType.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

#if NAME_KEY_DROP
        var match = await repository.FindConflictingNameAsync(request.Name.Trim(), request.Id, cancellationToken);
#else
        var match = (await legacyCodes.FindByNameAsync(request.Name.Trim(), request.Id, cancellationToken))?.Name;
#endif
        if (match is not null)
        {
            return Result.Failure(FruitTypeErrors.NameAlreadyExists(match));
        }

        var before = new { fruitType.Name, fruitType.Description };
        fruitType.Update(request.Name, request.Description);
        List<string> changed = [];
        if (before.Name != fruitType.Name)
        {
            changed.Add(nameof(FruitType.Name));
        }

        if (before.Description != fruitType.Description)
        {
            changed.Add(nameof(FruitType.Description));
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        var history = ChangeHistory.Create(
            entityType: nameof(FruitType), entityId: fruitType.Id, action: "Update",
            changedFields: string.Join(",", changed),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(new { fruitType.Name, fruitType.Description }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
