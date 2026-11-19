using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class SetAllocationsInputValidator : AbstractValidator<SetAllocationsInput>
{
    public SetAllocationsInputValidator()
    {
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        RuleFor(x => x.Reason).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignReasonRequired).WithMessage("Reason is required.");
        RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
        RuleFor(x => x.Allocations).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsRequired).WithMessage("Allocations is required.");
        RuleFor(x => x.Allocations).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsOutOfRange).WithMessage("Allocations must contain between 1 and 100 entries.");
        RuleFor(x => x.Allocations).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.DemandId).Distinct().Count() == v.Count)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsDuplicate).WithMessage("Allocations must not contain null or duplicate entries.");
        RuleForEach(x => x.Allocations).SetValidator(new AllocationInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsInvalidValue);
    }
}
