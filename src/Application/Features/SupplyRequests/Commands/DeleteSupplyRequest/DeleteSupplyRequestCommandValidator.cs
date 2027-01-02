using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Commands.DeleteSupplyRequest;

public sealed class DeleteSupplyRequestCommandValidator : AbstractValidator<DeleteSupplyRequestCommand>
{
    public DeleteSupplyRequestCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => string.IsNullOrEmpty(v) || RowVersionHelper.TryParse(v, out _)).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
    }
}
