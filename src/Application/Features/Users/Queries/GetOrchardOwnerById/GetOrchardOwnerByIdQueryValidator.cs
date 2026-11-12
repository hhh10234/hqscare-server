using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;

public sealed class GetOrchardOwnerByIdQueryValidator : AbstractValidator<GetOrchardOwnerByIdQuery>
{
    public GetOrchardOwnerByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");
    }
}
