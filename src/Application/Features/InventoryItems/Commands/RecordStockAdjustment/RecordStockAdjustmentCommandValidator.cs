using FluentValidation;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;

internal sealed class RecordStockAdjustmentCommandValidator : AbstractValidator<RecordStockAdjustmentCommand>
{
    public const decimal MaxPhysicalQuantity = 99_999_999_999_999.9999m;
    public const int MaxNoteLength = 500;

    public RecordStockAdjustmentCommandValidator()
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

        RuleFor(x => x.PhysicalQuantity)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.PhysicalQuantityRequired)
            .WithMessage("Physical quantity is required.");
        RuleFor(x => x.PhysicalQuantity)
            .Must(value => !value.HasValue || (value.Value >= 0m && value.Value <= MaxPhysicalQuantity && decimal.Round(value.Value, 4, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(InventoryItemValidationCodes.PhysicalQuantityOutOfRange)
            .WithMessage("Physical quantity must be non-negative, at most 99999999999999.9999, with at most four decimal places.");

        RuleFor(x => x.Reason)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.ReasonRequired)
            .WithMessage("Adjustment reason is required.");
        RuleFor(x => x.Reason)
            .IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.ReasonInvalidValue)
            .WithMessage("Adjustment reason is not a supported value.");

        RuleFor(x => x.Note)
            .Must(value => value is null || value.Trim().Length <= MaxNoteLength)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong)
            .WithMessage($"Note must not exceed {MaxNoteLength} characters.");

        RuleFor(x => x.Note)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .When(x => x.Reason == StockAdjustmentReason.Other)
            .WithErrorCode(InventoryItemValidationCodes.NoteRequiredForOtherReason)
            .WithMessage("Note is required when the adjustment reason is Other.");
    }
}
