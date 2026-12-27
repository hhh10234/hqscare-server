using FluentValidation;
using HQSCare.Application.Features.Allocations.Validation;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;

public sealed class RespondToAllocationCommandValidator : AbstractValidator<RespondToAllocationCommand>
{
    public RespondToAllocationCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.AllocationId).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.Action).Must(a => a is RespondToAllocationCommand.AcceptAction or RespondToAllocationCommand.DeclineAction)
            .WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
    }
}
