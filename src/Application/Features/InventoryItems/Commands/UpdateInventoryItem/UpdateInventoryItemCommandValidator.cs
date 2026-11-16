using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;

// The entity does not guard text length, so a missing rule here would reach SQL Server and become a 500.
internal sealed class UpdateInventoryItemCommandValidator : AbstractValidator<UpdateInventoryItemCommand>
{
    public UpdateInventoryItemCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.ItemId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.IdRequired)
            .WithMessage("Inventory item identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.ItemName).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired)
            .WithMessage("Item name is required.");
        RuleFor(x => x.ItemName)
            .Must(value => value is null || value.Trim().Length <= InventoryItem.MaxItemNameLength)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong)
            .WithMessage($"Item name must not exceed {InventoryItem.MaxItemNameLength} characters.");

        RuleFor(x => x.StockUnitId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired)
            .WithMessage("Stock unit identifier is required.");

        RuleFor(x => x.InputProductId)
            .Must(value => value is null || value.Value != Guid.Empty)
            .WithErrorCode(InventoryItemValidationCodes.InputProductIdInvalidValue)
            .WithMessage("Input product identifier must not be an empty GUID; send null for a local item.");

        RuleFor(x => x.PurchasePackage)
            .Must(value => value is null || value.Trim().Length <= InventoryItem.MaxPurchasePackageLength)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageTooLong)
            .WithMessage($"Purchase package must not exceed {InventoryItem.MaxPurchasePackageLength} characters.");

        RuleFor(x => x.ConversionFactor)
            .Must(InventoryItemReferenceRules.IsValidConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange)
            .WithMessage("Conversion factor must be greater than zero, at most 99999999999999.9999, with at most four decimal places.");
    }
}
