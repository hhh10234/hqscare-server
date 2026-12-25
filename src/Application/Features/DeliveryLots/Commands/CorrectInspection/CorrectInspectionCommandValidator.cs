using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;

public sealed class CorrectInspectionCommandValidator : AbstractValidator<CorrectInspectionCommand>
{
    public CorrectInspectionCommandValidator()
    {
        RuleFor(x => x.DeliveryLotId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("A correction reason is required.")
            .WithErrorCode(DeliveryLotValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(DeliveryLot.MaxCancellationReasonLength).WithErrorCode(DeliveryLotValidationCodes.ReasonTooLong);
        RuleFor(x => x.AcceptedQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.RejectedQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.AcceptedQuantity).Must(q => q is null || q >= 0 && q <= 99_999_999_999_999.9999m && decimal.Round(q.Value, 4) == q)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.RejectedQuantity).Must(q => q is null || q >= 0 && q <= 99_999_999_999_999.9999m && decimal.Round(q.Value, 4) == q)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.QualityResult).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.QualityResult).MaximumLength(500).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Grade).MaximumLength(100).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.RejectionReason).MaximumLength(500).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DowngradedQuantity).Must(BeQuantity).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ReturnedQuantity).Must(BeQuantity).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DestroyedQuantity).Must(BeQuantity).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DestructionReason).MaximumLength(500).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
    }

    private static bool BeQuantity(decimal? q) => q is null || q >= 0 && q <= 99_999_999_999_999.9999m && decimal.Round(q.Value, 4) == q;
}
