using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;

internal sealed class ConfirmInputHandoverCommandValidator : AbstractValidator<ConfirmInputHandoverCommand>
{
    public ConfirmInputHandoverCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).SetValidator(new ConfirmHandoverInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
