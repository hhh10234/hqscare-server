using FluentValidation;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;

internal sealed class GetInputProductByIdQueryValidator : AbstractValidator<GetInputProductByIdQuery>
{
    public GetInputProductByIdQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.IdRequired)
            .WithMessage("Input product identifier is required.");
    }
}
