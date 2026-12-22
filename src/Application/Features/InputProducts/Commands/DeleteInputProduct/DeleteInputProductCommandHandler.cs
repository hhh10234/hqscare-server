using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;

internal sealed class DeleteInputProductCommandHandler(
    IInputProductRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog) : IRequestHandler<DeleteInputProductCommand, Result>
{
    internal DeleteInputProductCommandHandler(
        IInputProductRepository repository, IChangeHistoryRepository historyRepository,
        ICurrentUser currentUser, TimeProvider clock)
        : this(repository, historyRepository, currentUser, clock, null)
    {
    }

    public async Task<Result> Handle(DeleteInputProductCommand request, CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion))
        {
            throw new InvalidOperationException("Row version must be validated before the handler runs.");
        }

        var product = await repository.GetForUpdateAsync(request.Id, rowVersion, cancellationToken);
        if (product is null)
        {
            return Result.Failure(InputProductErrors.NotFound(request.Id));
        }

        if (!product.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (catalog is not null)
        {
            var check = await catalog.CheckProductDeactivationAsync(product.Id, cancellationToken);
            if (check.IsFailure)
            {
                return check;
            }
        }

        // A reference added after this check is caught when saving (FK violation -> InputProduct.InUse in UnitOfWork).
        if (await repository.IsInUseAsync(product.Id, cancellationToken))
        {
            return Result.Failure(InputProductErrors.InUse);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(InputProduct), entityId: product.Id, action: "Delete",
            changedFields: null,
            oldValues: JsonSerializer.Serialize(InputProductSnapshot.Of(product)),
            newValues: null,
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        repository.Remove(product);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
