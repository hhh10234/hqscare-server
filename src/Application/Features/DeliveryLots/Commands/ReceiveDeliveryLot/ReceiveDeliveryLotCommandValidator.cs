using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;

public sealed class ReceiveDeliveryLotCommandValidator : AbstractValidator<ReceiveDeliveryLotCommand>
{
    public ReceiveDeliveryLotCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ReceivedQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.WeighingNote).MaximumLength(DeliveryLot.MaxWeighingNoteLength).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
    }
}
