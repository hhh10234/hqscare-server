using FluentValidation;
using HQSCare.Application.Features.ProtocolCompliance.Validation;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;

public sealed class GetProtocolComplianceReportQueryValidator : AbstractValidator<GetProtocolComplianceReportQuery>
{
    public GetProtocolComplianceReportQueryValidator()
    {
        RuleFor(x => x.VarietyLifecycleId)
            .NotEqual(Guid.Empty)
            .When(x => x.VarietyLifecycleId.HasValue)
            .WithErrorCode(ProtocolComplianceValidationCodes.VarietyLifecycleIdInvalidValue);

        RuleFor(x => x.VarietyId)
            .NotEqual(Guid.Empty)
            .When(x => x.VarietyId.HasValue)
            .WithErrorCode(ProtocolComplianceValidationCodes.VarietyIdInvalidValue);

        RuleFor(x => x.SeasonStatus)
            .IsInEnum()
            .When(x => x.SeasonStatus.HasValue)
            .WithErrorCode(ProtocolComplianceValidationCodes.SeasonStatusInvalidValue);

        RuleFor(x => x.PeriodEnd)
            .Must((request, end) => end is null || request.PeriodStart is null || end >= request.PeriodStart)
            .WithErrorCode(ProtocolComplianceValidationCodes.PeriodEndBeforeStart);
    }
}
