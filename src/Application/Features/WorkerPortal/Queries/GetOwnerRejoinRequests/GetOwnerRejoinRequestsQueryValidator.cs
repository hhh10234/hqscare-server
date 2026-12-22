using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;

public sealed class GetOwnerRejoinRequestsQueryValidator : WindowedPaginatedQueryValidator<GetOwnerRejoinRequestsQuery>
{
    public GetOwnerRejoinRequestsQueryValidator() : base(CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange)
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }
}
