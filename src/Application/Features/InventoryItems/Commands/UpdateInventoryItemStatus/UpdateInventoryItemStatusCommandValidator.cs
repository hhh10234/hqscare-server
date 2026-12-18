using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;

internal sealed class UpdateInventoryItemStatusCommandValidator : AbstractValidator<UpdateInventoryItemStatusCommand>
{
    public UpdateInventoryItemStatusCommandValidator()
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

        RuleFor(x => x.IsActive).NotNull()
            .WithErrorCode(InventoryItemValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
