using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;

public sealed class CancelDeliveryLotCommandValidator : AbstractValidator<CancelDeliveryLotCommand>
{
    public CancelDeliveryLotCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("A cancellation reason is required.")
            .WithErrorCode(DeliveryLotValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(DeliveryLot.MaxCancellationReasonLength).WithErrorCode(DeliveryLotValidationCodes.ReasonTooLong);
    }
}
