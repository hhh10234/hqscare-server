using FluentValidation;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;

public sealed class GetPlantPositionHistoryQueryValidator : AbstractValidator<GetPlantPositionHistoryQuery>
{
    public GetPlantPositionHistoryQueryValidator()
    {
        RuleFor(x => x.PositionId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.PlantPositionIdRequired)
                .WithMessage("Plant position ID is required.");
    }
}

