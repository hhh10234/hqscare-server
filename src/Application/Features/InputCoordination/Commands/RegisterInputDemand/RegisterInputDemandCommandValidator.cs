using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.RegisterInputDemand;

internal sealed class RegisterInputDemandCommandValidator : AbstractValidator<RegisterInputDemandCommand>
{
    public RegisterInputDemandCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.TargetOrchardId).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandTargetOrchardIdRequired).WithMessage("The target identifier is required.");
            body.RuleFor(x => x.CampaignItemId).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandCampaignItemIdRequired).WithMessage("The target identifier is required.");
            body.RuleFor(x => x.RequestedQuantity).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired).WithMessage("RequestedQuantity is required.");
            body.RuleFor(x => x.RequestedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange).WithMessage("RequestedQuantity is outside its supported range or precision.");
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
