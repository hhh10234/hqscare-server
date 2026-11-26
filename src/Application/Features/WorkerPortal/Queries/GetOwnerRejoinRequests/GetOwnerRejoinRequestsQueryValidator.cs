using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;

public sealed class GetOwnerRejoinRequestsQueryValidator : AbstractValidator<GetOwnerRejoinRequestsQuery>
{
    private const long _maxOffsetWindow = 10_000;

    public GetOwnerRejoinRequestsQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .Must((query, _) => query.PageNumber < 1 || query.PageSize < 1 || ((long)(query.PageNumber - 1) * query.PageSize) <= _maxOffsetWindow)
            .WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
