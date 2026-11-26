using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;

public sealed class GetSupplementaryRequestsQueryValidator : AbstractValidator<GetSupplementaryRequestsQuery>
{
    public GetSupplementaryRequestsQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThan(0).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
