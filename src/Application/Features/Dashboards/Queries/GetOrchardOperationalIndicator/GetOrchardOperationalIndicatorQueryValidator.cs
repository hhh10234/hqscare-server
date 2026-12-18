using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Validation;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;

public sealed class GetOrchardOperationalIndicatorQueryValidator : PaginatedQueryValidator<GetOrchardOperationalIndicatorQuery>
{
    public GetOrchardOperationalIndicatorQueryValidator()
    {
        RuleFor(x => x.Indicator)
            .NotEmpty()
                .WithErrorCode(DashboardValidationCodes.IndicatorInvalid)
                .WithMessage("Dashboard indicator cannot be empty.")
            .Must(OrchardDashboardIndicators.IsAllowed)
                .WithErrorCode(DashboardValidationCodes.IndicatorInvalid)
                .WithMessage("The specified dashboard indicator is invalid.");
    }
}
