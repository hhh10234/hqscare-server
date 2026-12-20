using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;

public sealed class GetPlantPositionsQueryValidator : AbstractValidator<GetPlantPositionsQuery>
{
    public GetPlantPositionsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);

        RuleFor(x => x.ZoneId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);

        RuleFor(x => x.RowId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);
    }
}
