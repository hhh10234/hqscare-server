using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;

public sealed class GetWorkerCurrentCompletionQueryValidator : AbstractValidator<GetWorkerCurrentCompletionQuery>
{
    public GetWorkerCurrentCompletionQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
    }
}
