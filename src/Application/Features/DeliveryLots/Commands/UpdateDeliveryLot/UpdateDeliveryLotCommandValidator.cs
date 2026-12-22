using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;

public sealed class UpdateDeliveryLotCommandValidator : AbstractValidator<UpdateDeliveryLotCommand>
{
    public UpdateDeliveryLotCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("A change reason is required.")
            .WithErrorCode(DeliveryLotValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(DeliveryLot.MaxCancellationReasonLength).WithErrorCode(DeliveryLotValidationCodes.ReasonTooLong);
        RuleFor(x => x.DeliveryDate).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveredQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveredQuantity).Must(q => q is null || q > 0 && q <= 99_999_999_999_999.9999m && decimal.Round(q.Value, 4) == q)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryInformation).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveryInformation).MaximumLength(1000).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryTripReference).Must(t => t is null || t.Trim().Length <= DeliveryLot.MaxDeliveryTripReferenceLength)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
    }
}
