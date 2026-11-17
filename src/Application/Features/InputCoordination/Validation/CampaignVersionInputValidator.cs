using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class CampaignVersionInputValidator : AbstractValidator<CampaignVersionInput>
{
    public CampaignVersionInputValidator()
    {
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
    }
}
