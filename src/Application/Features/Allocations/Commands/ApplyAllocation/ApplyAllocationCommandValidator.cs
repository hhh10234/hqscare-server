using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Allocations.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;

public sealed class ApplyAllocationCommandValidator : AbstractValidator<ApplyAllocationCommand>
{
    public ApplyAllocationCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.Pairs).NotEmpty().WithErrorCode(AllocationValidationCodes.PairsRequired);
        RuleFor(x => x.Pairs).Must(p => p is null || p.Where(i => i is not null).Select(i => (i.SupplyRequestItemId, i.MemberOrchardId)).Distinct().Count() == p.Count)
            .WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
        RuleForEach(x => x.Pairs).NotNull().WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
        RuleForEach(x => x.Pairs).ChildRules(pair =>
        {
            pair.RuleFor(x => x.SupplyRequestItemId).NotEmpty().WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
            pair.RuleFor(x => x.MemberOrchardId).NotEmpty().WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
            pair.RuleFor(x => x.Quantity).Must(q => q >= 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q))
                .WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
        }).WithErrorCode(AllocationValidationCodes.PairsInvalidValue);
        RuleFor(x => x.SnapshotToken).NotEmpty().WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
        RuleFor(x => x.ConfirmBelowTarget).NotNull().WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
        RuleFor(x => x.ConfirmAboveCommitment).NotNull().WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(AllocationValidationCodes.ApplyInvalidValue);
    }
}
