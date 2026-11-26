using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

public sealed class GetSupplementaryRequestQueryValidator : AbstractValidator<GetSupplementaryRequestQuery>
{
    public GetSupplementaryRequestQueryValidator() => RuleFor(x => x.Id).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
}
