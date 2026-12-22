using FluentValidation;
using HQSCare.Application.Features.Allocations.Validation;

namespace HQSCare.Application.Features.OfferResponses.Commands.RequestCommitmentAdjustment;

public sealed class RequestCommitmentAdjustmentCommandValidator : AbstractValidator<RequestCommitmentAdjustmentCommand>
{
    public RequestCommitmentAdjustmentCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.CommitmentId).NotEmpty().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.RequestedQuantity).NotNull().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
    }
}
