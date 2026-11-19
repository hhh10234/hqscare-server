using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class UpdateDemandInputValidator : AbstractValidator<UpdateDemandInput>
{
    public UpdateDemandInputValidator()
    {
        RuleFor(x => x.RequestedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired).WithMessage("RequestedQuantity is required.");
        RuleFor(x => x.RequestedQuantity).Must(v => !v.HasValue || (v.Value > 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange).WithMessage("RequestedQuantity is outside its supported range or precision.");
        RuleFor(x => x.Reason).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonRequired).WithMessage("Reason is required.");
        RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
    }
}
