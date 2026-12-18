using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.ExportCampaignDemandSummary;

internal sealed class ExportCampaignDemandSummaryQueryValidator : AbstractValidator<ExportCampaignDemandSummaryQuery>
{
    public ExportCampaignDemandSummaryQueryValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired)
            .WithMessage("The campaign identifier is required.");
    }
}
