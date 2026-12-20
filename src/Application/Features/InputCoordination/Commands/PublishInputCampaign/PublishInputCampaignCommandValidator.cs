using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;

internal sealed class PublishInputCampaignCommandValidator : AbstractValidator<PublishInputCampaignCommand>
{
    public PublishInputCampaignCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.ExpectedVersion).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
            body.RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
