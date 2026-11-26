using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;

public sealed class GetOutputContractAttachmentContentQueryValidator : AbstractValidator<GetOutputContractAttachmentContentQuery>
{
    public GetOutputContractAttachmentContentQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.AttachmentId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.AttachmentIdRequired);
    }
}
