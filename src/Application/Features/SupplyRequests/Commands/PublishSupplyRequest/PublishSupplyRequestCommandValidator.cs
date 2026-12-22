using FluentValidation;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;

public sealed class PublishSupplyRequestCommandValidator : AbstractValidator<PublishSupplyRequestCommand>
{
    public PublishSupplyRequestCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
    }
}
