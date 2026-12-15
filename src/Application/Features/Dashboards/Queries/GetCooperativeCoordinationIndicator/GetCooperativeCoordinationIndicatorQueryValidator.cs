using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Validation;

namespace HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationIndicator;

public sealed class GetCooperativeCoordinationIndicatorQueryValidator : PaginatedQueryValidator<GetCooperativeCoordinationIndicatorQuery>
{
    public GetCooperativeCoordinationIndicatorQueryValidator()
    {
        RuleFor(x => x.Indicator)
            .NotEmpty()
                .WithErrorCode(DashboardValidationCodes.IndicatorInvalid)
                .WithMessage("Dashboard indicator cannot be empty.")
            .Must(CooperativeDashboardIndicators.IsAllowed)
                .WithErrorCode(DashboardValidationCodes.IndicatorInvalid)
                .WithMessage("The specified dashboard indicator is invalid.");
    }
}
