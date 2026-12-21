using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;

internal sealed class UpdateInputProductStatusCommandHandler(
    IInputProductRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog) : IRequestHandler<UpdateInputProductStatusCommand, Result>
{
    internal UpdateInputProductStatusCommandHandler(
        IInputProductRepository repository, IChangeHistoryRepository historyRepository,
        ICurrentUser currentUser, TimeProvider clock)
        : this(repository, historyRepository, currentUser, clock, null)
    {
    }

    public async Task<Result> Handle(UpdateInputProductStatusCommand request, CancellationToken cancellationToken)
    {
        var active = request.IsActive ?? throw new InvalidOperationException("Active status is required.");
        var product = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (product is null)
        {
            return Result.Failure(InputProductErrors.NotFound(request.Id));
        }

        if (!product.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (!active && product.Status == MasterDataStatus.Active && catalog is not null)
        {
            var check = await catalog.CheckProductDeactivationAsync(product.Id, cancellationToken);
            if (check.IsFailure)
            {
                return check;
            }
        }

        var previous = product.Status;
        // Retiring keeps every campaign item and inventory item that already references the product (GBR-13).
        var transition = active ? product.Activate() : product.Retire();
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(InputProduct), entityId: product.Id, action: "StatusChange",
            changedFields: nameof(InputProduct.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previous.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = product.Status.ToString() }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
