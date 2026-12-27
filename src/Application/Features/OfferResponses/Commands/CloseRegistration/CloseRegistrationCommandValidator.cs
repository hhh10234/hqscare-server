using FluentValidation;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.OfferResponses.Commands.CloseRegistration;

public sealed class CloseRegistrationCommandValidator : AbstractValidator<CloseRegistrationCommand>
{
    public CloseRegistrationCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 0 || v.Length == 8).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
    }
}
