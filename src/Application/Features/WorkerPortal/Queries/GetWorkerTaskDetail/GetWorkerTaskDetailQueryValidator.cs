using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;

public sealed class GetWorkerTaskDetailQueryValidator : AbstractValidator<GetWorkerTaskDetailQuery>
{
    public GetWorkerTaskDetailQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
    }
}
