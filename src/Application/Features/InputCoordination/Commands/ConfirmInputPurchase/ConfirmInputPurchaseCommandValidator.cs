using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputPurchase;

internal sealed class ConfirmInputPurchaseCommandValidator : AbstractValidator<ConfirmInputPurchaseCommand>
{
    public ConfirmInputPurchaseCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).SetValidator(new ConfirmPurchaseInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
