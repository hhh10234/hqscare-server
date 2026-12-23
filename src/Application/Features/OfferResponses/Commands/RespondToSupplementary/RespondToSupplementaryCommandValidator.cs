using FluentValidation;
using HQSCare.Application.Features.Allocations.Validation;
using HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToSupplementary;

public sealed class RespondToSupplementaryCommandValidator : AbstractValidator<RespondToSupplementaryCommand>
{
    public RespondToSupplementaryCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.SupplementaryRequestId).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.Action).Must(a => a is RespondToAllocationCommand.AcceptAction or RespondToAllocationCommand.DeclineAction)
            .WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
    }
}
