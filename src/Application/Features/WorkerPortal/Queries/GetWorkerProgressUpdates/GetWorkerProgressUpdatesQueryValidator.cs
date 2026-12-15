using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;

public sealed class GetWorkerProgressUpdatesQueryValidator : WindowedPaginatedQueryValidator<GetWorkerProgressUpdatesQuery>
{
    public GetWorkerProgressUpdatesQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
    }
}
