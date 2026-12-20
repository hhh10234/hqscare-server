using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.CloseExpiredInputCampaign;

internal sealed class CloseExpiredInputCampaignCommandValidator : AbstractValidator<CloseExpiredInputCampaignCommand>
{
    public CloseExpiredInputCampaignCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(InputCoordinationValidationCodes.InputCampaignIdRequired)
            .WithMessage("The campaign identifier is required.");
    }
}
