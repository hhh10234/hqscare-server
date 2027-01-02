using FluentValidation;
using HQSCare.Application.Features.Dashboards.Validation;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalDashboard;

public sealed class GetOrchardOperationalDashboardQueryValidator : AbstractValidator<GetOrchardOperationalDashboardQuery>
{
    public GetOrchardOperationalDashboardQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEqual(Guid.Empty)
                .WithErrorCode(DashboardValidationCodes.OrchardIdInvalid)
                .WithMessage("Orchard ID must not be empty when provided.");
    }
}
