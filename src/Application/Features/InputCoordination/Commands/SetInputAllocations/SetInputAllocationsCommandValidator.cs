using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;

internal sealed class SetInputAllocationsCommandValidator : AbstractValidator<SetInputAllocationsCommand>
{
    public SetInputAllocationsCommandValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Body).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyRequired).WithMessage("Request body is required.");
        RuleFor(x => x.Body).ChildRules(body =>
        {
            body.RuleFor(x => x.ExpectedVersion).NotEmpty()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired).WithMessage("The original version is required.");
            body.RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
            body.RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 500)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
            body.RuleFor(x => x.Allocations).NotNull()
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsRequired).WithMessage("Allocations is required.");
            body.RuleFor(x => x.Allocations).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsOutOfRange).WithMessage("Allocations must contain between 1 and 100 entries.");
            body.RuleFor(x => x.Allocations).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.DemandId).Distinct().Count() == v.Count)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsDuplicate).WithMessage("Allocations must not contain null or duplicate entries.");
            body.RuleForEach(x => x.Allocations).ChildRules(item =>
            {
                item.RuleFor(x => x.DemandId).NotEmpty()
                    .WithErrorCode(InputCoordinationValidationCodes.InputDemandDemandIdRequired).WithMessage("The target identifier is required.");
                item.RuleFor(x => x.AllocatedQuantity).NotNull()
                    .WithErrorCode(InputCoordinationValidationCodes.InputDemandAllocatedQuantityRequired).WithMessage("AllocatedQuantity is required.");
                item.RuleFor(x => x.AllocatedQuantity).Must(v => !v.HasValue || (v.Value >= 0m && v.Value <= 99999999999999.9999m && v.Value % 0.0001m == 0m))
                    .WithErrorCode(InputCoordinationValidationCodes.InputDemandAllocatedQuantityOutOfRange).WithMessage("AllocatedQuantity is outside its supported range or precision.");
            }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignAllocationsInvalidValue);
        }).WithErrorCode(InputCoordinationValidationCodes.InputCampaignBodyInvalidValue).OverridePropertyName(string.Empty);
    }
}
