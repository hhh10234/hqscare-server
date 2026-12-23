using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts.Commands.RemoveContractDocument;

public sealed class RemoveContractDocumentCommandValidator : AbstractValidator<RemoveContractDocumentCommand>
{
    public RemoveContractDocumentCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.AttachmentId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.AttachmentIdRequired);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithErrorCode(OutputContractValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).Must(r => r is null || r.Trim().Length <= ContractDocumentRemoval.MaxReasonLength)
            .WithErrorCode(OutputContractValidationCodes.ReasonTooLong);
        RuleFor(x => x.ReplacementUploadId)
            .Must((x, id) => id is null ? x.ReplacementUploadRowVersion is null : id != Guid.Empty && !string.IsNullOrEmpty(x.ReplacementUploadRowVersion))
            .WithMessage("A replacement upload needs its row version.").WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }
}
