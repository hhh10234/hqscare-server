using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;

public sealed class CreateLocalToolCommandValidator : AbstractValidator<CreateLocalToolCommand>
{
    public CreateLocalToolCommandValidator()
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
    }
}
