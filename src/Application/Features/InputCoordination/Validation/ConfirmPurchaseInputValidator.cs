using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class ConfirmPurchaseInputValidator : AbstractValidator<ConfirmPurchaseInput>
{
    public ConfirmPurchaseInputValidator()
    {
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        RuleFor(x => x.Items).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsRequired).WithMessage("Items is required.");
        RuleFor(x => x.Items).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsOutOfRange).WithMessage("Items must contain between 1 and 100 entries.");
        RuleFor(x => x.Items).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.CampaignItemId).Distinct().Count() == v.Count)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsDuplicate).WithMessage("Items must not contain null or duplicate entries.");
        RuleForEach(x => x.Items).SetValidator(new PurchaseItemInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsInvalidValue);
    }
}
