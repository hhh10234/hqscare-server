using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVariety;

internal sealed class UpdateVarietyCommandHandler(
    IVarietyRepository repository,
#if !NAME_KEY_DROP
    IVarietyLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<UpdateVarietyCommand, Result>
{
    public async Task<Result> Handle(UpdateVarietyCommand request, CancellationToken cancellationToken)
    {
        var variety = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (variety is null)
        {
            return Result.Failure(VarietyErrors.NotFound(request.Id));
        }

        if (!variety.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

#if NAME_KEY_DROP
        var match = await repository.FindConflictingNameAsync(
            variety.FruitTypeId, request.Name.Trim(), request.Id, cancellationToken);
#else
        var match = (await legacyCodes.FindByNameAsync(
            variety.FruitTypeId, request.Name.Trim(), request.Id, cancellationToken))?.Name;
#endif
        if (match is not null)
        {
            return Result.Failure(VarietyErrors.NameAlreadyExists(match));
        }

        var before = new { variety.Name, variety.Description };
        variety.Update(request.Name, request.Description);
        List<string> changed = [];
        if (before.Name != variety.Name)
        {
            changed.Add(nameof(Variety.Name));
        }

        if (before.Description != variety.Description)
        {
            changed.Add(nameof(Variety.Description));
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        var history = ChangeHistory.Create(
            entityType: nameof(Variety), entityId: variety.Id, action: "Update",
            changedFields: string.Join(",", changed),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(new { variety.Name, variety.Description }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
