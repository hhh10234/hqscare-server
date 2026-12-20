using FluentValidation;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;

public sealed class CloseSupplyRequestCommandValidator : AbstractValidator<CloseSupplyRequestCommand>
{
    public CloseSupplyRequestCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 0 || v.Length == 8).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("A closure reason is required.").WithErrorCode(SupplyRequestValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(SupplyRequestValidationCodes.ReasonTooLong);
    }
}
