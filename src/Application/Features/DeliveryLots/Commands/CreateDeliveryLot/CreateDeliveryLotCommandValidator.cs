using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;

public sealed class CreateDeliveryLotCommandValidator : AbstractValidator<CreateDeliveryLotCommand>
{
    public CreateDeliveryLotCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.LotCode).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.LotCode).MaximumLength(50).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.SupplyRequestItemId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.ZoneId).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        // D6: every new lot names the harvest it comes from (GBR-133).
        RuleFor(x => x.HarvestRecordId).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.HarvestRecordId).Must(id => id is null || id != Guid.Empty).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.SupplementaryRequestId).Must(id => id is null || id != Guid.Empty).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryDate).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveryDate).Must(d => d is null || d <= clock.GetVietnamToday()).WithMessage("The delivery date must not be after today in Vietnam.")
            .WithErrorCode(DeliveryLotValidationCodes.DeliveryDateInFuture);
        RuleFor(x => x.DeliveredQuantity).NotNull().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveredQuantity).Must(q => q is null || q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryInformation).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveryInformation).MaximumLength(1000).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryTripReference).Must(t => t is null || t.Trim().Length <= Domain.Entities.DeliveryLot.MaxDeliveryTripReferenceLength)
            .WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
    }
}
