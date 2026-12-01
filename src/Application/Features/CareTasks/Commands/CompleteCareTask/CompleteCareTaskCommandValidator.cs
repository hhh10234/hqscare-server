using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;

public sealed class CompleteCareTaskCommandValidator : AbstractValidator<CompleteCareTaskCommand>
{
    public CompleteCareTaskCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.PhotoAttachmentIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired)
            .Must(ids => ids.All(id => id != Guid.Empty))
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired)
            .Must(ids => ids.Count <= 10)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit);

        RuleFor(x => x.CompletionNotes)
            .MaximumLength(500)
            .When(x => x.CompletionNotes is not null)
            .WithErrorCode(CareTaskValidationCodes.CompletionNotesMaxLength);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
