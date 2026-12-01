using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingById;

public sealed class GetFindingByIdQueryValidator : AbstractValidator<GetFindingByIdQuery>
{
    public GetFindingByIdQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.FindingId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.FindingIdInvalid)
            .WithMessage("Finding identifier cannot be empty.");
    }
}
