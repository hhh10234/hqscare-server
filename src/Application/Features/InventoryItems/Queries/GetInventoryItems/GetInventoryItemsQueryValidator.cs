using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;

internal sealed class GetInventoryItemsQueryValidator : PaginatedQueryValidator<GetInventoryItemsQuery>
{
    public GetInventoryItemsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.ItemType).IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeInvalidValue)
            .WithMessage("Item type must be ConsumableMaterial or ReusableTool.")
            .When(x => x.ItemType.HasValue);
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Retired.")
            .When(x => x.Status.HasValue);
        RuleFor(x => x.SortBy).IsInEnum()
            .WithErrorCode(InventoryItemValidationCodes.SortByInvalidValue)
            .WithMessage("Sort field must be ItemName, ItemType, Status, OnHandQuantity or AvailableQuantity.")
            .When(x => x.SortBy.HasValue);
        RuleFor(x => x.SortDirection).IsInEnum()
            .WithErrorCode(CommonValidationCodes.SortDirectionInvalidValue)
            .WithMessage("Sort direction must be Asc or Desc.")
            .When(x => x.SortDirection.HasValue);
    }
}
