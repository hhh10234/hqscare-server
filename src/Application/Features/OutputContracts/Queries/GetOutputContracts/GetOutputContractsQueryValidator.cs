using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;

public sealed class GetOutputContractsQueryValidator : PaginatedQueryValidator<GetOutputContractsQuery>
{
    private const int SearchTermMaxLength = 200;

    public GetOutputContractsQueryValidator()
    {
        RuleFor(x => x.SearchTerm).Must(term => term is null || term.Trim().Length <= SearchTermMaxLength)
            .WithErrorCode(OutputContractValidationCodes.SearchTermTooLong).WithMessage("SearchTerm must not exceed 200 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(OutputContractValidationCodes.StatusInvalidValue).WithMessage("Status is invalid.");
        RuleFor(x => x.SignedTo).Must((query, to) => to is null || query.SignedFrom is null || to >= query.SignedFrom)
            .WithErrorCode(OutputContractValidationCodes.SignedToBeforeSignedFrom).WithMessage("SignedTo must not be earlier than SignedFrom.");
    }
}
