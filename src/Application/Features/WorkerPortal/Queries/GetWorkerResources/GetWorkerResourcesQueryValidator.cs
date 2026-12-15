using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;

public sealed class GetWorkerResourcesQueryValidator : WindowedPaginatedQueryValidator<GetWorkerResourcesQuery>
{
    public GetWorkerResourcesQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
    }
}
