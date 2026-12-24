using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Commands.RespondToReceipt;

public sealed class RespondToReceiptCommandValidator : AbstractValidator<RespondToReceiptCommand>
{
    public RespondToReceiptCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Action).Must(a => a is RespondToReceiptCommand.AcknowledgeAction or RespondToReceiptCommand.DisputeAction)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(DeliveryLot.MaxReceiptDisputeReasonLength).WithErrorCode(DeliveryLotValidationCodes.ReasonTooLong);
    }
}
