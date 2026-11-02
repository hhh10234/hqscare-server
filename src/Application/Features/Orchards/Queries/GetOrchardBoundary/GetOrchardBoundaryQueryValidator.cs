using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;

public sealed class GetOrchardBoundaryQueryValidator : AbstractValidator<GetOrchardBoundaryQuery>
{
    public GetOrchardBoundaryQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");
    }
}
