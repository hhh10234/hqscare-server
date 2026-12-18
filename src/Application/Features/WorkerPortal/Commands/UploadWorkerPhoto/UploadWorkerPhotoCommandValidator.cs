using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;

public sealed class UploadWorkerPhotoCommandValidator : AbstractValidator<UploadWorkerPhotoCommand>
{
    public UploadWorkerPhotoCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.FileSource)
            .NotNull()
            .WithErrorCode(CareTaskValidationCodes.FileSourceRequired);
    }
}
