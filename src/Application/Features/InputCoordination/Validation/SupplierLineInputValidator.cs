using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class SupplierLineInputValidator : AbstractValidator<SupplierLineInput>
{
    public SupplierLineInputValidator()
    {
        RuleFor(x => x.CampaignItemId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryCampaignItemIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.ReceivedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityRequired).WithMessage("ReceivedQuantity is required.");
        RuleFor(x => x.ReceivedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityOutOfRange).WithMessage("ReceivedQuantity is outside its supported range or precision.");
        RuleFor(x => x.Note).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.SupplierDeliveryNoteTooLong).WithMessage("Note must not exceed 500 characters.");
    }
}
