using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;

internal sealed class RecordToolPurchaseCommandValidator : AbstractValidator<RecordToolPurchaseCommand>
{
    public const decimal MaxAmount = 9999999999999999.99m;
    public const int MaxNoteLength = 500;

    /// <summary>
    /// Parameterless constructor required for metadata inspection and reflection-based validation scanning.
    /// Application DI uses the injected clock overload.
    /// </summary>
    public RecordToolPurchaseCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public RecordToolPurchaseCommandValidator(TimeProvider clock)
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

        RuleFor(x => x.PurchasedAt)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtRequired)
            .WithMessage("Purchase timestamp is required.");
        RuleFor(x => x.PurchasedAt)
            .Must(value => !value.HasValue || (value.Value.ToUniversalTime() > DateTimeOffset.MinValue && value.Value.ToUniversalTime() <= clock.GetUtcNow()))
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtOutOfRange)
            .WithMessage("Purchase timestamp must be greater than DateTimeOffset.MinValue and cannot be in the future.");

        RuleFor(x => x.Quantity)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.QuantityRequired)
            .WithMessage("Quantity is required.");
        RuleFor(x => x.Quantity)
            .Must(value => !value.HasValue || value.Value > 0)
            .WithErrorCode(InventoryItemValidationCodes.QuantityOutOfRange)
            .WithMessage("Quantity must be greater than zero.");

        RuleFor(x => x.Amount)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.AmountRequired)
            .WithMessage("Amount is required.");
        RuleFor(x => x.Amount)
            .Must(value => !value.HasValue || (value.Value >= 0m && value.Value <= MaxAmount && decimal.Round(value.Value, 2, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(InventoryItemValidationCodes.AmountOutOfRange)
            .WithMessage("Amount must be non-negative, at most 9999999999999999.99, with at most two decimal places.");

        RuleFor(x => x.Note)
            .Must(value => value is null || value.Trim().Length <= MaxNoteLength)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong)
            .WithMessage($"Note must not exceed {MaxNoteLength} characters.");
    }
}
