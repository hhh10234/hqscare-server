using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;

internal sealed class GetCoordinationDocumentsQueryValidator : PaginatedQueryValidator<GetCoordinationDocumentsQuery>
{
    public GetCoordinationDocumentsQueryValidator()
    {
        RuleFor(x => x.TargetType).Cascade(CascadeMode.Stop).NotEmpty()
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeRequired).WithMessage("The document target type is required.")
            .Must(x => x is nameof(InputCampaign) or nameof(SupplierDelivery) or nameof(InputHandover))
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeInvalidValue).WithMessage("The document target type is invalid.");
        RuleFor(x => x.TargetId).NotEmpty().WithErrorCode(CoordinationDocumentValidationCodes.TargetIdRequired)
            .WithMessage("The target identifier is required.");
    }
}
