using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Commitments.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

public sealed class SubmitCommitmentsCommandValidator : AbstractValidator<SubmitCommitmentsCommand>
{
    public SubmitCommitmentsCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(CommitmentValidationCodes.ItemsRequired);
        RuleFor(x => x.Items).Must(items => items is null || items.Where(i => i is not null).Select(i => i.SupplyRequestItemId).Distinct().Count() == items.Count)
            .WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.SupplyRequestItemId).NotEmpty().WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.Quantity).Must(q => q.HasValue && q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
                .WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.Notes).MaximumLength(500).WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.TermsVersion).Must(v => v is null or >= 1).WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
        }).WithErrorCode(CommitmentValidationCodes.ItemsInvalidValue);
    }
}
