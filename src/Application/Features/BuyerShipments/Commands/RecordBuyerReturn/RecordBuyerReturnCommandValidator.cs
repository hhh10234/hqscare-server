using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.BuyerShipments.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordBuyerReturn;

public sealed class RecordBuyerReturnCommandValidator : AbstractValidator<RecordBuyerReturnCommand>
{
    private const string Code = BuyerShipmentValidationCodes.ReturnInvalidValue;

    public RecordBuyerReturnCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.ShipmentId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.ReturnDate).NotNull().WithErrorCode(Code);
        RuleFor(x => x.ReturnDate).Must(d => d is null || d <= clock.GetVietnamToday())
            .WithMessage("The return date must not be after today in Vietnam.").WithErrorCode(Code);
        RuleFor(x => x.ReasonGroup).NotNull().WithErrorCode(Code);
        RuleFor(x => x.ReasonGroup).IsInEnum().WithErrorCode(Code);
        RuleFor(x => x.Note).MaximumLength(BuyerShipment.MaxNoteLength).WithErrorCode(Code);
        RuleFor(x => x.Lines).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.Lines).Must(lines => lines is null || lines.All(l => l is { Quantity: not null } && l.ShipmentLineId != Guid.Empty))
            .WithMessage("Each line needs a shipment line and a quantity.").WithErrorCode(Code);
    }
}
