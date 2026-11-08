using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;

public sealed class GetInventoryItemsPagedQueryValidator : AbstractValidator<GetInventoryItemsPagedQuery>
{
    public GetInventoryItemsPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(InventoryItemValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(InventoryItemValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(InventoryItemValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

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
