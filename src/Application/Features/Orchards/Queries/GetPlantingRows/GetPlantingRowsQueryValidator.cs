using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;

public sealed class GetPlantingRowsQueryValidator : PaginatedQueryValidator<GetPlantingRowsQuery>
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
    }
}
