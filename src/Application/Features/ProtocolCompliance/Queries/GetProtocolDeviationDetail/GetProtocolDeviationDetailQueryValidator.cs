using FluentValidation;
using HQSCare.Application.Features.ProtocolCompliance.Validation;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolDeviationDetail;

public sealed class GetProtocolDeviationDetailQueryValidator : AbstractValidator<GetProtocolDeviationDetailQuery>
{
    public GetProtocolDeviationDetailQueryValidator()
    {
        RuleFor(x => x.AdjustmentId)
            .NotEmpty()
            .WithErrorCode(ProtocolComplianceValidationCodes.AdjustmentIdRequired);
    }
}
