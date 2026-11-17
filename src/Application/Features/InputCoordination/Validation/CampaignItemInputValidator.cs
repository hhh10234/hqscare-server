using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class CampaignItemInputValidator : AbstractValidator<CampaignItemInput>
{
    public CampaignItemInputValidator()
    {
        RuleFor(x => x.InputProductId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignInputProductIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.UnitId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.EstimatedUnitPrice).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceRequired).WithMessage("EstimatedUnitPrice is required.");
        RuleFor(x => x.EstimatedUnitPrice).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 9999999999999999.99m && v.Value % 0.01m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceOutOfRange).WithMessage("EstimatedUnitPrice is outside its supported range or precision.");
        RuleFor(x => x.OfferedQuantity).Must(v => !v.HasValue || (v.Value > 0 && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignOfferedQuantityOutOfRange).WithMessage("Offered quantity must be positive and use at most four decimal places.");
    }
}
