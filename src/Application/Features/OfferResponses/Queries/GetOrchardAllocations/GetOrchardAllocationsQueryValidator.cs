using FluentValidation;
using HQSCare.Application.Features.Allocations.Validation;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetOrchardAllocations;

public sealed class GetOrchardAllocationsQueryValidator : AbstractValidator<GetOrchardAllocationsQuery>
{
    public GetOrchardAllocationsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
        RuleFor(x => x.ResponseStatus).IsInEnum().WithErrorCode(AllocationValidationCodes.ResponseInvalidValue);
    }
}
