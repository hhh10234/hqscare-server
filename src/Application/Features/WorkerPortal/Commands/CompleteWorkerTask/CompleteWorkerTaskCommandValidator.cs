using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;

public sealed class CompleteWorkerTaskCommandValidator : AbstractValidator<CompleteWorkerTaskCommand>
{
    public CompleteWorkerTaskCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.PhotoAttachmentIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired)
            .Must(ids => ids!.All(id => id != Guid.Empty))
            .WithErrorCode(WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem)
            .Must(ids => ids!.Count <= 10)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit)
            .Must(ids => ids!.Distinct().Count() == ids!.Count)
            .WithErrorCode(WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate);

        RuleFor(x => x.CompletionNotes)
            .MaximumLength(500)
            .When(x => x.CompletionNotes is not null)
            .WithErrorCode(CareTaskValidationCodes.CompletionNotesMaxLength);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion!)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
