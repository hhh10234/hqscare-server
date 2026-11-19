using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class PurchaseItemInputValidator : AbstractValidator<PurchaseItemInput>
{
    public PurchaseItemInputValidator()
    {
        RuleFor(x => x.CampaignItemId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.PurchasedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPurchasedQuantityRequired).WithMessage("PurchasedQuantity is required.");
        RuleFor(x => x.PurchasedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPurchasedQuantityOutOfRange).WithMessage("PurchasedQuantity is outside its supported range or precision.");
        RuleFor(x => x.UnitPrice).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitPriceRequired).WithMessage("UnitPrice is required.");
        RuleFor(x => x.UnitPrice).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 9999999999999999.99m && v.Value % 0.01m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitPriceOutOfRange).WithMessage("UnitPrice is outside its supported range or precision.");
        RuleFor(x => x.SupplierReference).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierReferenceRequired).WithMessage("SupplierReference is required.");
        RuleFor(x => x.SupplierReference).Must(v => v is null || v.Trim().Length <= 100)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierReferenceTooLong).WithMessage("SupplierReference must not exceed 100 characters.");
        RuleFor(x => x.ExpectedDeliveryDate).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedDeliveryDateRequired).WithMessage("ExpectedDeliveryDate is required.");
    }
}
