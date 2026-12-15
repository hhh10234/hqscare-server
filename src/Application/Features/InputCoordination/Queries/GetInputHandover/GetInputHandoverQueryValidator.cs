using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandover;

internal sealed class GetInputHandoverQueryValidator : AbstractValidator<GetInputHandoverQuery>
{
    public GetInputHandoverQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverIdRequired).WithMessage("The target identifier is required.");
    }
}
