using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.BuyerShipments.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordShipment;

public sealed class RecordShipmentCommandValidator : AbstractValidator<RecordShipmentCommand>
{
    private const string Code = BuyerShipmentValidationCodes.ShipmentInvalidValue;

    public RecordShipmentCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.ShipmentCode).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.ShipmentCode).MaximumLength(BuyerShipment.MaxShipmentCodeLength).WithErrorCode(Code);
        RuleFor(x => x.ShipmentDate).NotNull().WithErrorCode(Code);
        RuleFor(x => x.ShipmentDate).Must(d => d is null || d <= clock.GetVietnamToday())
            .WithMessage("The shipment date must not be after today in Vietnam.").WithErrorCode(Code);
        RuleFor(x => x.Note).MaximumLength(BuyerShipment.MaxNoteLength).WithErrorCode(Code);
        RuleFor(x => x.Lines).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.Lines).Must(lines => lines is null || lines.All(l => l is { Quantity: not null } && l.DeliveryLotId != Guid.Empty))
            .WithMessage("Each line needs a delivery lot and a quantity.").WithErrorCode(Code);
        RuleFor(x => x.UploadIds).NotNull().WithErrorCode(Code);
        RuleFor(x => x.UploadRowVersions).NotNull().WithErrorCode(Code);
        RuleFor(x => x.UploadRowVersions).Must((x, tokens) => tokens is null || x.UploadIds is not null &&
                x.UploadIds.Distinct().Count() == x.UploadIds.Count && tokens.Count == x.UploadIds.Count &&
                x.UploadIds.All(id => id != Guid.Empty && tokens.ContainsKey(id.ToString("D"))))
            .WithMessage("Upload row versions must match distinct upload identifiers.").WithErrorCode(Code);
    }
}
