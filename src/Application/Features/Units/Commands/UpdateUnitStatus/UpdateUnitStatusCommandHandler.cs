using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnitStatus;

internal sealed class UpdateUnitStatusCommandHandler(
    IUnitRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog) : IRequestHandler<UpdateUnitStatusCommand, Result>
{
    internal UpdateUnitStatusCommandHandler(
        IUnitRepository repository, IChangeHistoryRepository historyRepository,
        ICurrentUser currentUser, TimeProvider clock)
        : this(repository, historyRepository, currentUser, clock, null)
    {
    }

    public async Task<Result> Handle(UpdateUnitStatusCommand request, CancellationToken cancellationToken)
    {
        var active = request.IsActive ?? throw new InvalidOperationException("Active status is required.");
        var unit = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (unit is null)
        {
            return Result.Failure(UnitErrors.NotFound(request.Id));
        }

        if (!unit.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (!active && unit.Status == MasterDataStatus.Active && catalog is not null)
        {
            var check = await catalog.CheckUnitDeactivationAsync(unit.Id, cancellationToken);
            if (check.IsFailure)
            {
                return check;
            }
        }

        var previous = unit.Status;
        var transition = active ? unit.Activate() : unit.Retire();
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(HQSCare.Domain.Entities.Unit), entityId: unit.Id, action: "StatusChange",
            changedFields: nameof(HQSCare.Domain.Entities.Unit.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previous.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = unit.Status.ToString() }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
