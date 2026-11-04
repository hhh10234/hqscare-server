using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;

internal sealed class GetMemberOrchardByIdQueryValidator : AbstractValidator<GetMemberOrchardByIdQuery>
{
    public GetMemberOrchardByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired)
            .WithMessage("Orchard identifier is required.");
    }
}
