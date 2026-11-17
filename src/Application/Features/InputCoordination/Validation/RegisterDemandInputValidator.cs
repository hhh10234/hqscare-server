using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class RegisterDemandInputValidator : AbstractValidator<RegisterDemandInput>
{
    public RegisterDemandInputValidator()
    {
        RuleFor(x => x.TargetOrchardId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandTargetOrchardIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.CampaignItemId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandCampaignItemIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.RequestedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired).WithMessage("RequestedQuantity is required.");
        RuleFor(x => x.RequestedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange).WithMessage("RequestedQuantity is outside its supported range or precision.");
    }
}
