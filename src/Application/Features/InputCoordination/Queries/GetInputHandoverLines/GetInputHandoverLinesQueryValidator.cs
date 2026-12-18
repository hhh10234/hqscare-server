using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;

internal sealed class GetInputHandoverLinesQueryValidator : PaginatedQueryValidator<GetInputHandoverLinesQuery>
{
    public GetInputHandoverLinesQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverIdRequired).WithMessage("The target identifier is required.");
    }
}
