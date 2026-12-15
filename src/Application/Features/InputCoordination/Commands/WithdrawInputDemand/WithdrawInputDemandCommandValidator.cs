using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.WithdrawInputDemand;

internal sealed class WithdrawInputDemandCommandValidator : AbstractValidator<WithdrawInputDemandCommand>
{
    public WithdrawInputDemandCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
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
