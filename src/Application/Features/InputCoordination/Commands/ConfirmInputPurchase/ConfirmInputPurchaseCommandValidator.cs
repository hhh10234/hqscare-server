using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputPurchase;

internal sealed class ConfirmInputPurchaseCommandValidator : AbstractValidator<ConfirmInputPurchaseCommand>
{
    public ConfirmInputPurchaseCommandValidator()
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
            body.RuleFor(x => x.Items).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsRequired).WithMessage("Items is required.");
            body.RuleFor(x => x.Items).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsOutOfRange).WithMessage("Items must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Items).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.CampaignItemId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsDuplicate).WithMessage("Items must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Items).ChildRules(item =>
            {
                item.RuleFor(x => x.CampaignItemId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired).WithMessage("The target identifier is required.");
                item.RuleFor(x => x.PurchasedQuantity).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPurchasedQuantityRequired).WithMessage("PurchasedQuantity is required.");
                item.RuleFor(x => x.PurchasedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPurchasedQuantityOutOfRange).WithMessage("PurchasedQuantity is outside its supported range or precision.");
                item.RuleFor(x => x.UnitPrice).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitPriceRequired).WithMessage("UnitPrice is required.");
                item.RuleFor(x => x.UnitPrice).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 9999999999999999.99m && v.Value % 0.01m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignUnitPriceOutOfRange).WithMessage("UnitPrice is outside its supported range or precision.");
                item.RuleFor(x => x.SupplierReference).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierReferenceRequired).WithMessage("SupplierReference is required.");
                item.RuleFor(x => x.SupplierReference).Must(v => v is null || v.Trim().Length <= 100)
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSupplierReferenceTooLong).WithMessage("SupplierReference must not exceed 100 characters.");
                item.RuleFor(x => x.ExpectedDeliveryDate).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedDeliveryDateRequired).WithMessage("ExpectedDeliveryDate is required.");
            }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignItemsInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
