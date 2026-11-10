using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;

public sealed class GetAvailableOrchardsQueryValidator : AbstractValidator<GetAvailableOrchardsQuery>
{
    public GetAvailableOrchardsQueryValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageNumber)
            .Must((query, pageNumber) => ((long)pageNumber - 1) * query.PageSize <= int.MaxValue)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithMessage("Page number is too large for the specified page size.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
                .WithMessage("Page size must be between 1 and 100.");
    }
}
