using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;

public sealed class UploadCareTaskPhotoCommandValidator : AbstractValidator<UploadCareTaskPhotoCommand>
{
    public UploadCareTaskPhotoCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.TaskIdRequired);

        RuleFor(x => x.FileSource)
            .NotNull()
            .WithErrorCode(CareTaskValidationCodes.FileSourceRequired);
    }
}
