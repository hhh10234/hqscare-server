using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;

internal sealed class UploadCoordinationDocumentCommandValidator : AbstractValidator<UploadCoordinationDocumentCommand>
{
    public UploadCoordinationDocumentCommandValidator()
    {
        RuleFor(x => x.TargetType).Cascade(CascadeMode.Stop).NotEmpty()
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeRequired).WithMessage("The document target type is required.")
            .Must(x => x is nameof(InputCampaign) or nameof(SupplierDelivery) or nameof(InputHandover))
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeInvalidValue).WithMessage("The document target type is invalid.");
        RuleFor(x => x.TargetId).NotEmpty().WithErrorCode(CoordinationDocumentValidationCodes.TargetIdRequired)
            .WithMessage("The target identifier is required.");
        RuleFor(x => x.FileName).Must(x => !string.IsNullOrWhiteSpace(x) && x.Length <= Attachment.MaxFileNameLength &&
            x == Path.GetFileName(x) && !x.Contains('\\') && !x.Any(char.IsControl))
            .WithErrorCode(CoordinationDocumentValidationCodes.FileNameInvalidFormat).WithMessage("A valid file name is required.");
        RuleFor(x => x.Content).Must(x => x is { Length: > 0 and <= 10485760 })
            .WithErrorCode(CoordinationDocumentValidationCodes.ContentOutOfRange).WithMessage("Document content must be between 1 byte and 10 MiB.");
    }
}
