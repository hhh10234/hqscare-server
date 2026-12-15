using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.UpdateInputDemand;

internal sealed class UpdateInputDemandCommandValidator : AbstractValidator<UpdateInputDemandCommand>
{
    public UpdateInputDemandCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.RequestedQuantity).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired).WithMessage("RequestedQuantity is required.");
            body.RuleFor(x => x.RequestedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange).WithMessage("RequestedQuantity is outside its supported range or precision.");
            body.RuleFor(x => x.Reason).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonRequired).WithMessage("Reason is required.");
            body.RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 500)
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
            body.RuleFor(x => x.ExpectedVersion).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionRequired).WithMessage("The original version is required.");
            body.RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
                .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
