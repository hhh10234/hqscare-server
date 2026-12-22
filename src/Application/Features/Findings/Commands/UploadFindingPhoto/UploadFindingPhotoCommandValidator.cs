using FluentValidation;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.Features.Findings.Commands.UploadFindingPhoto;

public sealed class UploadFindingPhotoCommandValidator : AbstractValidator<UploadFindingPhotoCommand>
{
    public UploadFindingPhotoCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(FindingValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.FindingId)
            .NotEmpty()
            .WithErrorCode(FindingValidationCodes.FindingIdRequired)
            .WithMessage("Finding identifier cannot be empty.");

        RuleFor(x => x.FileSource)
            .NotNull()
            .WithErrorCode(FindingValidationCodes.PhotoFileRequired)
            .WithMessage("A finding photo file is required.");
    }
}
