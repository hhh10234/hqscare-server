using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropCatalog.Validation;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogVarieties;

internal sealed class GetCropCatalogVarietiesQueryValidator : AbstractValidator<GetCropCatalogVarietiesQuery>
{
    public GetCropCatalogVarietiesQueryValidator()
    {
        RuleFor(x => x.FruitTypeId).NotEmpty()
            .WithErrorCode(CropCatalogValidationCodes.FruitTypeIdRequired)
            .WithMessage("Fruit type identifier is required.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, PaginationValidationExtensions.DefaultMaxPageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(CropCatalogValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.");
        RuleFor(x => x.FilterScope).IsInEnum()
            .WithErrorCode(CropCatalogValidationCodes.FilterScopeInvalidValue)
            .WithMessage("Filter scope must be FruitType or Variety.");
        RuleFor(x => x.Cursor).Length(1, 2048)
            .WithErrorCode(CropCatalogValidationCodes.CursorInvalidValue)
            .WithMessage("Cursor must contain between 1 and 2048 characters.");
    }
}
