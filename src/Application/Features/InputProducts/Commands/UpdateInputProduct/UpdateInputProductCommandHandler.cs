using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;

internal sealed class UpdateInputProductCommandHandler(
    IInputProductRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog = null) : IRequestHandler<UpdateInputProductCommand, Result>
{
    public async Task<Result> Handle(UpdateInputProductCommand request, CancellationToken cancellationToken)
    {
        var product = await repository.GetForUpdateAsync(request.Id, request.RowVersion, cancellationToken);
        if (product is null)
        {
            return Result.Failure(InputProductErrors.NotFound(request.Id));
        }

        if (!product.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var before = InputProductSnapshot.Of(product);
        // Update first so the duplicate check uses the normalized values; a failure result is never saved (ADR-009).
        product.Update(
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
            product.ProductName, product.Manufacturer, product.Id, cancellationToken);
        if (match is not null)
        {
            return Result.Failure(InputProductErrors.NameAlreadyExists(match.ProductName, match.Manufacturer));
        }

        var after = InputProductSnapshot.Of(product);
        var changed = ChangedFields(before, after);
        if (request.UnitLinks is not null)
        {
            ArgumentNullException.ThrowIfNull(catalog);
            var choices = request.UnitLinks.Select(link => new ProductUnitChoice(
                link.UnitId, link.IsStockUnit!.Value, link.IsPurchaseUnit!.Value,
                link.ConversionFactor, link.IsDefaultPurchase!.Value)).ToArray();
            var result = await catalog.SetForProductAsync(product.Id, choices, cancellationToken);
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
            entityType: nameof(InputProduct), entityId: product.Id, action: "Update",
            changedFields: string.Join(",", changed),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(after),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }

    private static List<string> ChangedFields(InputProductSnapshot before, InputProductSnapshot after)
    {
        List<string> changed = [];
        if (before.ProductName != after.ProductName)
        {
            changed.Add(nameof(InputProduct.ProductName));
        }

        if (before.Category != after.Category)
        {
            changed.Add(nameof(InputProduct.Category));
        }

        if (before.PurchasePackage != after.PurchasePackage)
        {
            changed.Add(nameof(InputProduct.PurchasePackage));
        }

        if (before.Brand != after.Brand)
        {
            changed.Add(nameof(InputProduct.Brand));
        }

        if (before.Manufacturer != after.Manufacturer)
        {
            changed.Add(nameof(InputProduct.Manufacturer));
        }

        if (before.ActiveIngredient != after.ActiveIngredient)
        {
            changed.Add(nameof(InputProduct.ActiveIngredient));
        }

        if (before.RegistrationCode != after.RegistrationCode)
        {
            changed.Add(nameof(InputProduct.RegistrationCode));
        }

        if (before.VietGapPermittedStatus != after.VietGapPermittedStatus)
        {
            changed.Add(nameof(InputProduct.VietGapPermittedStatus));
        }

        if (before.PreHarvestIntervalDays != after.PreHarvestIntervalDays)
        {
            changed.Add(nameof(InputProduct.PreHarvestIntervalDays));
        }

        if (before.ReEntryIntervalHours != after.ReEntryIntervalHours)
        {
            changed.Add(nameof(InputProduct.ReEntryIntervalHours));
        }

        if (before.UsageRestrictionNote != after.UsageRestrictionNote)
        {
            changed.Add(nameof(InputProduct.UsageRestrictionNote));
        }

        return changed;
    }
}
