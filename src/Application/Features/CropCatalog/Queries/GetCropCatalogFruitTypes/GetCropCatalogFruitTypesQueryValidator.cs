using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropCatalog.Validation;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogFruitTypes;

internal sealed class GetCropCatalogFruitTypesQueryValidator : PaginatedQueryValidator<GetCropCatalogFruitTypesQuery>
{
    public GetCropCatalogFruitTypesQueryValidator()
    {
        RuleFor(x => x.FruitTypeId).NotEqual(Guid.Empty)
            .WithErrorCode(CropCatalogValidationCodes.FruitTypeIdRequired)
            .WithMessage("Fruit type identifier must not be empty.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(CropCatalogValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.");
        RuleFor(x => x.FilterScope).IsInEnum()
            .WithErrorCode(CropCatalogValidationCodes.FilterScopeInvalidValue)
            .WithMessage("Filter scope must be FruitType or Variety.");
    }
}
