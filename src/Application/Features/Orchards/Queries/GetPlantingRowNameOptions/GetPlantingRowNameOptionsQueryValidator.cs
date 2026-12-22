using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;

internal sealed class GetPlantingRowNameOptionsQueryValidator : PaginatedQueryValidator<GetPlantingRowNameOptionsQuery>
{
    public GetPlantingRowNameOptionsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.ZoneId).NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
    }
}
