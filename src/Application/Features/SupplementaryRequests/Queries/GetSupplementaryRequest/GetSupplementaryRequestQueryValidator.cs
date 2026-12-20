using FluentValidation;
using HQSCare.Application.Features.SupplementaryRequests.Validation;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

public sealed class GetSupplementaryRequestQueryValidator : AbstractValidator<GetSupplementaryRequestQuery>
{
    public GetSupplementaryRequestQueryValidator() => RuleFor(x => x.Id).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
}
