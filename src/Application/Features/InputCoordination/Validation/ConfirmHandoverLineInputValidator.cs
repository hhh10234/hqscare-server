using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class ConfirmHandoverLineInputValidator : AbstractValidator<ConfirmHandoverLineInput>
{
    public ConfirmHandoverLineInputValidator()
    {
        RuleFor(x => x.HandoverLineId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverHandoverLineIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.ReceivedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverReceivedQuantityRequired).WithMessage("ReceivedQuantity is required.");
        RuleFor(x => x.ReceivedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverReceivedQuantityOutOfRange).WithMessage("ReceivedQuantity is outside its supported range or precision.");
        RuleFor(x => x.DiscrepancyReason).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverDiscrepancyReasonTooLong).WithMessage("DiscrepancyReason must not exceed 500 characters.");
        When(x => x.ReceivedQuantity > 0, () =>
        {
        RuleFor(x => x.InventoryItemId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverInventoryItemIdRequired).WithMessage("An inventory item is required for a positive receipt.");
        RuleFor(x => x.ExpectedInventoryVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedInventoryVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        });
    }
}
