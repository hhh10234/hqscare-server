using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class HandoverLineInputValidator : AbstractValidator<HandoverLineInput>
{
    public HandoverLineInputValidator()
    {
        RuleFor(x => x.CampaignItemId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverCampaignItemIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.HandoverQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverQuantityRequired).WithMessage("HandoverQuantity is required.");
        RuleFor(x => x.HandoverQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverQuantityOutOfRange).WithMessage("HandoverQuantity is outside its supported range or precision.");
    }
}
