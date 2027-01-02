using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.SupplementaryRequests.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;

public sealed class CreateSupplementaryRequestsCommandValidator : AbstractValidator<CreateSupplementaryRequestsCommand>
{
    public CreateSupplementaryRequestsCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.ItemId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ItemIdRequired);
        RuleFor(x => x.Recipients).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
        RuleFor(x => x.Recipients).Must(r => r is null || r.Where(i => i is not null).Select(i => i.MemberOrchardId).Distinct().Count() == r.Count)
            .WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleForEach(x => x.Recipients).NotNull().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
        RuleForEach(x => x.Recipients).ChildRules(r =>
        {
            r.RuleFor(x => x.MemberOrchardId).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
            r.RuleFor(x => x.AdditionalQuantity).Must(q => q.HasValue && q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
                .WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        }).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.DeliveryDeadline).NotNull().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
        RuleFor(x => x.DeliveryDeadline).Must(d => d is null || d >= clock.GetVietnamToday()).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ResponseInformation).NotEmpty().WithErrorCode(SupplementaryRequestValidationCodes.FieldRequired);
        RuleFor(x => x.ResponseInformation).MaximumLength(500).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
        RuleFor(x => x.Notes).MaximumLength(500).WithErrorCode(SupplementaryRequestValidationCodes.FieldInvalidValue);
    }
}
