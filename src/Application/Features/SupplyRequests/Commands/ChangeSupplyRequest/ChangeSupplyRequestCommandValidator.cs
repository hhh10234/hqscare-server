using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;

public sealed class ChangeSupplyRequestCommandValidator : AbstractValidator<ChangeSupplyRequestCommand>
{
    public ChangeSupplyRequestCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 0 || v.Length == 8).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("A change reason is required.").WithErrorCode(SupplyRequestValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(SupplyRequestValidationCodes.ReasonTooLong);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.ItemsRequired);
        RuleFor(x => x.Items).Must(items => items is null || items.Where(i => i?.Id is not null).Select(i => i.Id).Distinct().Count() ==
            items.Count(i => i?.Id is not null)).WithMessage("Each item may appear once.").WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.Id).Must(id => id.HasValue && id != Guid.Empty).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x).Must(x => x.ResponseDeadline.HasValue || x.QuantityNeeded.HasValue || x.QualityCriteria is not null ||
                x.MemberPurchasePrice.HasValue || x.DowngradedMemberPrice.HasValue || x.ServiceFeePerUnit.HasValue ||
                x.DeliveryDeadline.HasValue).WithMessage("A change line must change at least one field.")
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QuantityNeeded).Must(q => q is null || q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QualityCriteria).Must(q => q is null || !string.IsNullOrWhiteSpace(q))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QualityCriteria).MaximumLength(1000).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.MemberPurchasePrice).Must(p => p is null || SupplyRequestItem.IsValidMemberPurchasePrice(p.Value))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.DowngradedMemberPrice).Must(p => p is null || p > 0 && SupplyRequestItem.IsValidMemberPurchasePrice(p.Value))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            // The upper limit depends on the member price in force and is checked by the domain.
            item.RuleFor(x => x.ServiceFeePerUnit).Must(fee => fee is null || fee >= 0m && decimal.Round(fee.Value, 2) == fee)
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        }).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
    }
}
