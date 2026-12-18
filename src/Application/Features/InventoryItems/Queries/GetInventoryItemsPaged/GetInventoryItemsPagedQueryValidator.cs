using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;

public sealed class GetInventoryItemsPagedQueryValidator : PaginatedQueryValidator<GetInventoryItemsPagedQuery>
{
    public GetInventoryItemsPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.SearchTerm)
            .Must(s => s is null || s.Trim().Length <= 100)
            .WithErrorCode(InventoryItemValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");

        RuleFor(x => x.ItemType)
            .IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeInvalidValue)
            .WithMessage("Item type is invalid.")
            .When(x => x.ItemType.HasValue);

        RuleFor(x => x.Status)
            .IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.StatusInvalidValue)
            .WithMessage("Status is invalid.")
            .When(x => x.Status.HasValue);
    }
}
