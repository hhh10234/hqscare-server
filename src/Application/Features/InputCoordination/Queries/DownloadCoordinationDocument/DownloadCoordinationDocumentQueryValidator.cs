using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.DownloadCoordinationDocument;

internal sealed class DownloadCoordinationDocumentQueryValidator : AbstractValidator<DownloadCoordinationDocumentQuery>
{
    public DownloadCoordinationDocumentQueryValidator()
    {
        RuleFor(x => x.TargetType).Cascade(CascadeMode.Stop).NotEmpty()
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeRequired).WithMessage("The document target type is required.")
            .Must(x => x is nameof(InputCampaign) or nameof(SupplierDelivery) or nameof(InputHandover))
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeInvalidValue).WithMessage("The document target type is invalid.");
        RuleFor(x => x.TargetId).NotEmpty().WithErrorCode(CoordinationDocumentValidationCodes.TargetIdRequired)
            .WithMessage("The target identifier is required.");
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(CoordinationDocumentValidationCodes.IdRequired)
            .WithMessage("The document identifier is required.");
    }
}
