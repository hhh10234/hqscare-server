using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;

internal sealed class RecordToolStatusChangeCommandValidator : AbstractValidator<RecordToolStatusChangeCommand>
{
    public const int MaxNoteLength = 500;

    public RecordToolStatusChangeCommandValidator()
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

        RuleFor(x => x.Quantity)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.QuantityRequired)
            .WithMessage("Quantity is required.");
        RuleFor(x => x.Quantity)
            .Must(value => !value.HasValue || value.Value > 0)
            .WithErrorCode(InventoryItemValidationCodes.QuantityOutOfRange)
            .WithMessage("Quantity must be greater than zero.");

        RuleFor(x => x.FromStatus)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.FromStatusRequired)
            .WithMessage("Source tool status is required.");
        RuleFor(x => x.FromStatus)
            .IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.FromStatusInvalidValue)
            .WithMessage("Source tool status is not a supported value.");

        RuleFor(x => x.ToStatus)
            .NotNull()
            .WithErrorCode(InventoryItemValidationCodes.ToStatusRequired)
            .WithMessage("Destination tool status is required.");
        RuleFor(x => x.ToStatus)
            .IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.ToStatusInvalidValue)
            .WithMessage("Destination tool status is not a supported value.");

        RuleFor(x => x.Note)
            .Must(value => value is null || value.Trim().Length <= MaxNoteLength)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong)
            .WithMessage($"Note must not exceed {MaxNoteLength} characters.");
    }
}
