using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class AllocationInputValidator : AbstractValidator<AllocationInput>
{
    public AllocationInputValidator()
    {
        RuleFor(x => x.DemandId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandDemandIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.AllocatedQuantity).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandAllocatedQuantityRequired).WithMessage("AllocatedQuantity is required.");
        RuleFor(x => x.AllocatedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandAllocatedQuantityOutOfRange).WithMessage("AllocatedQuantity is outside its supported range or precision.");
    }
}
