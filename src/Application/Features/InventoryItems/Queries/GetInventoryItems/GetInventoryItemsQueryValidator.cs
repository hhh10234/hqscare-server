using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;

internal sealed class GetInventoryItemsQueryValidator : AbstractValidator<GetInventoryItemsQuery>
{
    public GetInventoryItemsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);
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
