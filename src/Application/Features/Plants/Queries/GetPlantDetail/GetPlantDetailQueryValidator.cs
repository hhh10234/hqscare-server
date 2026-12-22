using FluentValidation;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantDetail;

public sealed class GetPlantDetailQueryValidator : AbstractValidator<GetPlantDetailQuery>
{
    public GetPlantDetailQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.IdRequired)
                .WithMessage("Plant ID is required.");
    }
}

