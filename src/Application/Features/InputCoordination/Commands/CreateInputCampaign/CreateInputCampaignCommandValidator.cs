using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

internal sealed class CreateInputCampaignCommandValidator : AbstractValidator<CreateInputCampaignCommand>
{
    public CreateInputCampaignCommandValidator()
    {
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).SetValidator(new CreateCampaignInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
