using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Validation;

internal static class LocalInventoryItemValidation
{
    internal static void AddRules<T>(AbstractValidator<T> validator,
        Expression<Func<T, Guid>> orchardId, Expression<Func<T, string>> itemName, Expression<Func<T, Guid>> stockUnitId)
    {
        validator.RuleFor(orchardId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        validator.RuleFor(itemName)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired)
            .WithMessage("Item name is required.");

        validator.RuleFor(itemName)
            .Must(name => name is null || name.Trim().Length <= InventoryItem.MaxItemNameLength)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong)
            .WithMessage($"Item name must not exceed {InventoryItem.MaxItemNameLength} characters.");

        validator.RuleFor(stockUnitId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired)
            .WithMessage("Stock unit identifier is required.");
    }
}
