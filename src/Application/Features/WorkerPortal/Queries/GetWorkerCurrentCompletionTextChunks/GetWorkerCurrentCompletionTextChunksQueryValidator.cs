using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionTextChunks;

public sealed class GetWorkerCurrentCompletionTextChunksQueryValidator : AbstractValidator<GetWorkerCurrentCompletionTextChunksQuery>
{
    public GetWorkerCurrentCompletionTextChunksQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.Field)
            .Must(IsAllowedField)
            .WithErrorCode(WorkerPortalValidationCodes.CompletionTextFieldInvalid);

        RuleFor(x => x.HistoryRowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);

        RuleFor(x => x.PageNumber)
            .InclusiveBetween(1L, WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
            .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);
    }

    private static bool IsAllowedField(string? field) =>
        string.Equals(field, "completionNotes", StringComparison.Ordinal)
        || string.Equals(field, "reworkReason", StringComparison.Ordinal);
}
