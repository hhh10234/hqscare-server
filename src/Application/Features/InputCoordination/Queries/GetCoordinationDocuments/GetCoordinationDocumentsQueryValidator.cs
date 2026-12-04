using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;

internal sealed class GetCoordinationDocumentsQueryValidator : AbstractValidator<GetCoordinationDocumentsQuery>
{
    public GetCoordinationDocumentsQueryValidator()
    {
        RuleFor(x => x.TargetType).Cascade(CascadeMode.Stop).NotEmpty()
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeRequired).WithMessage("The document target type is required.")
            .Must(x => x is nameof(InputCampaign) or nameof(SupplierDelivery) or nameof(InputHandover))
            .WithErrorCode(CoordinationDocumentValidationCodes.TargetTypeInvalidValue).WithMessage("The document target type is invalid.");
        RuleFor(x => x.TargetId).NotEmpty().WithErrorCode(CoordinationDocumentValidationCodes.TargetIdRequired)
            .WithMessage("The target identifier is required.");
        RuleFor(x => x.PageNumber).Must((x, page) => page >= 1 && (long)(page - 1) * x.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange).WithMessage("Page number is outside the supported range.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");
    }
}
