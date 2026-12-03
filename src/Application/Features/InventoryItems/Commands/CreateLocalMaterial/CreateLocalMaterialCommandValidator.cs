using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;

public sealed class CreateLocalMaterialCommandValidator : AbstractValidator<CreateLocalMaterialCommand>
{
    public CreateLocalMaterialCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ItemName)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired)
            .WithMessage("Item name is required.");

        RuleFor(x => x.ItemName)
            .Must(x => x is null || x.Trim().Length <= InventoryItem.MaxItemNameLength)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong)
            .WithMessage($"Item name must not exceed {InventoryItem.MaxItemNameLength} characters.");

        RuleFor(x => x.StockUnitId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired)
            .WithMessage("Stock unit identifier is required.");

        RuleFor(x => x.ConversionFactor)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequired)
            .WithMessage("Conversion factor is required.");

        When(x => x.ConversionFactor.HasValue, () =>
        {
            RuleFor(x => x.ConversionFactor)
                .Must(v => v!.Value > 0m)
                .WithErrorCode(InventoryItemValidationCodes.ConversionFactorPositive)
                .WithMessage("Conversion factor must be greater than zero.")
                .Must(v => v!.Value <= 99999999999999.9999m)
                .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange)
                .WithMessage("Conversion factor exceeds maximum range.")
                .Must(v => v!.Value % 0.0001m == 0m)
                .WithErrorCode(InventoryItemValidationCodes.ConversionFactorPrecisionInvalid)
                .WithMessage("Conversion factor precision is invalid.");
        });

        RuleFor(x => x.PurchasePackageUnitId)
            .Must(value => value is null || value.Value != Guid.Empty)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue)
            .WithMessage("Purchase package unit identifier must not be an empty GUID; omit it when the material is bought in its stock unit.");

        // Without a package unit the material is bought in its stock unit (SPEC §22.2).
        RuleFor(x => x.ConversionFactor)
            .Must(value => value is null || value.Value == 1.0m)
            .When(x => x.PurchasePackageUnitId is null && InventoryItemReferenceRules.IsValidConversionFactor(x.ConversionFactor))
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit)
            .WithMessage("Conversion factor must be 1 when no purchase package unit is supplied.");
    }
}
