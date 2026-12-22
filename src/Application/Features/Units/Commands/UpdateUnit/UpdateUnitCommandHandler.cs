using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnit;

internal sealed class UpdateUnitCommandHandler(
    IUnitRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog = null) : IRequestHandler<UpdateUnitCommand, Result>
{
    public async Task<Result> Handle(UpdateUnitCommand request, CancellationToken cancellationToken)
    {
        var unit = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (unit is null)
        {
            return Result.Failure(UnitErrors.NotFound(request.Id));
        }

        if (!unit.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var match = await repository.GetByNameAsync(request.Name.Trim(), request.Id, cancellationToken);
        if (match is not null)
        {
            return Result.Failure(UnitErrors.NameAlreadyExists(match.Name, match.Code));
        }

        var before = new { unit.Name, unit.Description };
        unit.Update(request.Name, request.Description);
        List<string> changed = [];
        if (before.Name != unit.Name)
        {
            changed.Add(nameof(HQSCare.Domain.Entities.Unit.Name));
        }

        if (before.Description != unit.Description)
        {
            changed.Add(nameof(HQSCare.Domain.Entities.Unit.Description));
        }

        if (request.InputProductLinks is not null)
        {
            ArgumentNullException.ThrowIfNull(catalog);
            var choices = request.InputProductLinks.Select(link => new ProductUnitChoice(
                link.InputProductId, link.IsStockUnit!.Value, link.IsPurchaseUnit!.Value,
                link.ConversionFactor, link.IsDefaultPurchase!.Value)).ToArray();
            var result = await catalog.SetForUnitAsync(unit.Id, choices, cancellationToken);
            if (result.IsFailure)
            {
                return result;
            }
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        var history = ChangeHistory.Create(
            entityType: nameof(HQSCare.Domain.Entities.Unit), entityId: unit.Id, action: "Update",
            changedFields: string.Join(",", changed),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(new { unit.Name, unit.Description }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
