using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

public sealed class GetWorkerCompletionHistoryQueryValidator : WorkerPortalPaginatedQueryValidator<GetWorkerCompletionHistoryQuery>
{
    public GetWorkerCompletionHistoryQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.HistoryRowVersion)
            .NotEmpty()
            .When(x => x.PageNumber > 1)
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired);

        RuleFor(x => x.HistoryRowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .When(x => x.HistoryRowVersion is not null
                && (x.PageNumber <= 1 || !string.IsNullOrWhiteSpace(x.HistoryRowVersion)))
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);
    }
}
