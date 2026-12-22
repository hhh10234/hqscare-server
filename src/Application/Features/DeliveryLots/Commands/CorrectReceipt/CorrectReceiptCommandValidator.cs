using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectReceipt;

public sealed class CorrectReceiptCommandValidator : AbstractValidator<CorrectReceiptCommand>
{
    public CorrectReceiptCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("A correction reason is required.")
            .WithErrorCode(DeliveryLotValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(DeliveryLotValidationCodes.ReasonTooLong);
        RuleFor(x => x.ReceivedQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.WeighingNote).MaximumLength(DeliveryLot.MaxWeighingNoteLength).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
    }
}
