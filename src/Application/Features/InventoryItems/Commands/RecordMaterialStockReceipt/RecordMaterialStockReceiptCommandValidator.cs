using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;

internal sealed class RecordMaterialStockReceiptCommandValidator : AbstractValidator<RecordMaterialStockReceiptCommand>
{
    public const int MaxNoteLength = 500;

    /// <summary>
    /// Parameterless constructor required for metadata inspection and reflection-based validation scanning.
    /// Application DI uses the injected clock overload.
    /// </summary>
    public RecordMaterialStockReceiptCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public RecordMaterialStockReceiptCommandValidator(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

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

        RuleFor(x => x.ReceivedAt)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtRequired)
            .WithMessage("Receipt timestamp is required.");
        RuleFor(x => x.ReceivedAt)
            .Must(value => !value.HasValue || (value.Value.ToUniversalTime() > DateTimeOffset.MinValue && value.Value.ToUniversalTime() <= clock.GetUtcNow()))
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtOutOfRange)
            .WithMessage("Receipt timestamp must be greater than DateTimeOffset.MinValue and cannot be in the future.");

        RuleFor(x => x.PackageQuantity)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.PackageQuantityRequired)
            .WithMessage("Package quantity is required.");
        RuleFor(x => x.PackageQuantity)
            .Must(value => !value.HasValue || (value.Value > 0m && value.Value <= MaterialStockReceiptRules.MaxDecimal184 && Math.Round(value.Value, 4, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(InventoryItemValidationCodes.PackageQuantityOutOfRange)
            .WithMessage("Package quantity must be greater than zero, at most 99999999999999.9999, with at most four decimal places.");

        RuleFor(x => x.PackagePrice)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.PackagePriceRequired)
            .WithMessage("Package price is required.");
        RuleFor(x => x.PackagePrice)
            .Must(value => !value.HasValue || (value.Value > 0m && value.Value <= MaterialStockReceiptRules.MaxDecimal184 && Math.Round(value.Value, 4, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(InventoryItemValidationCodes.PackagePriceOutOfRange)
            .WithMessage("Package price must be greater than zero, at most 99999999999999.9999, with at most four decimal places.");

        RuleFor(x => x.SourceType)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.SourceTypeRequired)
            .WithMessage("Movement source type is required.");
        RuleFor(x => x.SourceType)
            .Must(value => !value.HasValue || value.Value == MovementSourceType.PrivatePurchase)
            .WithErrorCode(InventoryItemValidationCodes.SourceTypeInvalidValue)
            .WithMessage("Movement source type must be PrivatePurchase.");

        RuleFor(x => x.Note)
            .Must(value => value is null || value.Trim().Length <= MaxNoteLength)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong)
            .WithMessage($"Note must not exceed {MaxNoteLength} characters.");

        RuleFor(x => x.PackageUnitId)
            .Must(value => value is null || value.Value != Guid.Empty)
            .WithErrorCode(InventoryItemValidationCodes.PackageUnitIdInvalidValue)
            .WithMessage("Package unit identifier must not be an empty GUID; omit both package fields to use the item's default package.");
        RuleFor(x => x.PackageUnitId)
            .NotNull()
            .When(x => x.QuantityPerPackage.HasValue)
            .WithErrorCode(InventoryItemValidationCodes.PackageUnitIdRequired)
            .WithMessage("Package unit identifier is required when quantity per package is supplied.");

        RuleFor(x => x.QuantityPerPackage)
            .NotNull()
            .When(x => x.PackageUnitId.HasValue)
            .WithErrorCode(InventoryItemValidationCodes.QuantityPerPackageRequired)
            .WithMessage("Quantity per package is required when a package unit is supplied.");
        RuleFor(x => x.QuantityPerPackage)
            .Must(value => !value.HasValue || (value.Value > 0m && value.Value <= MaterialStockReceiptRules.MaxDecimal184 && Math.Round(value.Value, 4, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(InventoryItemValidationCodes.QuantityPerPackageOutOfRange)
            .WithMessage("Quantity per package must be greater than zero, at most 99999999999999.9999, with at most four decimal places.");
    }
}
