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

        RuleFor(x => x.PurchasePackage)
            .Must(x => x is null || x.Trim().Length <= InventoryItem.MaxPurchasePackageLength)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageTooLong)
            .WithMessage($"Purchase package must not exceed {InventoryItem.MaxPurchasePackageLength} characters.");
    }
}
