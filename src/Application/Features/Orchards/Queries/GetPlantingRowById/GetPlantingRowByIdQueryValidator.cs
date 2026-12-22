using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;

public sealed class GetPlantingRowByIdQueryValidator : AbstractValidator<GetPlantingRowByIdQuery>
{
    public GetPlantingRowByIdQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.RowId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowIdRequired)
                .WithMessage("Planting row identifier is required.");
    }
}
