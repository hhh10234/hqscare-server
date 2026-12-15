using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

public sealed class GetOutputContractAttachmentsQueryValidator : PaginatedQueryValidator<GetOutputContractAttachmentsQuery>
{
    public GetOutputContractAttachmentsQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
    }
}
