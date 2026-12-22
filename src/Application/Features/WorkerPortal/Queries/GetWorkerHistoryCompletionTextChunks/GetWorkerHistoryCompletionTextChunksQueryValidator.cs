using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;

public sealed class GetWorkerHistoryCompletionTextChunksQueryValidator : WorkerPortalPaginatedQueryValidator<GetWorkerHistoryCompletionTextChunksQuery>
{
    public GetWorkerHistoryCompletionTextChunksQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.HistoryOrdinal)
            .InclusiveBetween(0L, WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
            .WithErrorCode(WorkerPortalValidationCodes.HistoryOrdinalInvalid);

        RuleFor(x => x.Field)
            .Must(IsAllowedField)
            .WithErrorCode(WorkerPortalValidationCodes.CompletionTextFieldInvalid);

        RuleFor(x => x.HistoryRowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);
    }

    private static bool IsAllowedField(string? field) =>
        string.Equals(field, "completionNotes", StringComparison.Ordinal)
        || string.Equals(field, "reworkReason", StringComparison.Ordinal);
}
