using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.InventoryItems.Validation;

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

        RuleFor(x => x.PurchasePackageUnitId)
            .Must(value => value is null || value.Value != Guid.Empty)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue)
            .WithMessage("Purchase package unit identifier must not be an empty GUID; omit it when the material is bought in its stock unit.");

        RuleFor(x => x.ConversionFactor)
            .Must(InventoryItemReferenceRules.IsValidConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange)
            .WithMessage("Conversion factor must be greater than zero, at most 99999999999999.9999, with at most four decimal places.");

        // Without a package unit the material is bought in its stock unit (SPEC §22.2).
        RuleFor(x => x.ConversionFactor)
            .Must(value => value is null || value.Value == 1.0m)
            .When(x => x.PurchasePackageUnitId is null && InventoryItemReferenceRules.IsValidConversionFactor(x.ConversionFactor))
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit)
            .WithMessage("Conversion factor must be 1 when no purchase package unit is supplied.");
    }
}
