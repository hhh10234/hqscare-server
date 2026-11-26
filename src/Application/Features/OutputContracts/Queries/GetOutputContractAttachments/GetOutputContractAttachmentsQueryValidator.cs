using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

public sealed class GetOutputContractAttachmentsQueryValidator : AbstractValidator<GetOutputContractAttachmentsQuery>
{
    public GetOutputContractAttachmentsQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange).WithMessage("Page number must be at least 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange).WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.PageNumber)
            .Must((q, n) => ((long)n - 1) * q.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange).WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);
    }
}
