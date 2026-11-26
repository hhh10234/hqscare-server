using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

public sealed class GetWorkerCompletionHistoryQueryValidator : AbstractValidator<GetWorkerCompletionHistoryQuery>
{
    public GetWorkerCompletionHistoryQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.PageNumber)
            .InclusiveBetween(1L, WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
            .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);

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
