using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;

public sealed class CreateWorkerProgressUpdateCommandValidator : AbstractValidator<CreateWorkerProgressUpdateCommand>
{
    public CreateWorkerProgressUpdateCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.Note)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.NoteRequired)
            .Must(note => string.IsNullOrWhiteSpace(note) || note.Trim().Length <= ProgressUpdate.MaxNoteLength)
            .WithErrorCode(WorkerPortalValidationCodes.NoteMaxLength);

        RuleFor(x => x.IssueFlag)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.IssueFlagRequired)
            .Must(IsAllowedIssueFlag)
            .WithErrorCode(WorkerPortalValidationCodes.IssueFlagInvalid);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }

    private static bool IsAllowedIssueFlag(string? issueFlag)
    {
        if (string.IsNullOrWhiteSpace(issueFlag))
        {
            return false;
        }

        var value = issueFlag.Trim();
        return string.Equals(value, nameof(ProgressIssue.None), StringComparison.Ordinal)
            || string.Equals(value, nameof(ProgressIssue.MaterialShortage), StringComparison.Ordinal)
            || string.Equals(value, nameof(ProgressIssue.ToolIssue), StringComparison.Ordinal);
    }
}
