using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;

internal sealed class GetPlantingRowNameOptionsQueryValidator : AbstractValidator<GetPlantingRowNameOptionsQuery>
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
    }
}
