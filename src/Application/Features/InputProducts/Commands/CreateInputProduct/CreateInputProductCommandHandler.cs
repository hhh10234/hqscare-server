using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;

internal sealed class CreateInputProductCommandHandler(
    IInputProductRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog = null)
    : IRequestHandler<CreateInputProductCommand, Result<CreateInputProductResponse>>
{
    public async Task<Result<CreateInputProductResponse>> Handle(
        CreateInputProductCommand request, CancellationToken cancellationToken)
    {
        // The entity normalizes the text (trim, blank optional value -> null), so the duplicate check compares the
        // values that will actually be stored and hit the unique index.
        var product = InputProduct.Create(
            request.ProductName,
            request.Category,
            request.PurchasePackage,
            request.Brand,
            request.Manufacturer,
            request.ActiveIngredient,
            request.RegistrationCode,
            request.VietGapPermittedStatus,
            request.PreHarvestIntervalDays,
            request.ReEntryIntervalHours,
            request.UsageRestrictionNote);

        var match = await repository.GetByNameAndManufacturerAsync(
            product.ProductName, product.Manufacturer, ct: cancellationToken);
        if (match is not null)
        {
            return Result.Failure<CreateInputProductResponse>(
                InputProductErrors.NameAlreadyExists(match.ProductName, match.Manufacturer));
        }

        var history = ChangeHistory.Create(
            entityType: nameof(InputProduct),
            entityId: product.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(InputProductSnapshot.Of(product)),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await repository.AddAsync(product, cancellationToken);
        if (request.UnitLinks is not null)
        {
            ArgumentNullException.ThrowIfNull(catalog);
            var choices = request.UnitLinks.Select(link => new ProductUnitChoice(
                link.UnitId, link.IsStockUnit!.Value, link.IsPurchaseUnit!.Value,
                link.ConversionFactor, link.IsDefaultPurchase!.Value)).ToArray();
            var result = await catalog.SetForProductAsync(product.Id, choices, cancellationToken);
            if (result.IsFailure)
            {
                return Result.Failure<CreateInputProductResponse>(result.Error);
            }
        }

        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateInputProductResponse(product.Id));
    }
}
