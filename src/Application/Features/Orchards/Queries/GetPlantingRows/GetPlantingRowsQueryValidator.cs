using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;

public sealed class GetPlantingRowsQueryValidator : AbstractValidator<GetPlantingRowsQuery>
{
    public GetPlantingRowsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithMessage("Page number must be greater than or equal to 1.")
            .Must((query, pageNumber) => (long)(pageNumber - 1) * query.PageSize <= int.MaxValue)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithMessage("Page number and page size combination causes offset overflow.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
                .WithMessage("Page size must be between 1 and 100.");
    }
}
