using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;

public sealed class GetInventoryItemByIdQueryValidator : AbstractValidator<GetInventoryItemByIdQuery>
{
    public GetInventoryItemByIdQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ItemId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.ItemIdRequired)
            .WithMessage("Inventory item identifier is required.");
    }
}
