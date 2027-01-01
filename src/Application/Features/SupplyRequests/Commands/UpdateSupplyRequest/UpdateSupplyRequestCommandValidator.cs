using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

public sealed class UpdateSupplyRequestCommandValidator : AbstractValidator<UpdateSupplyRequestCommand>
{
    public UpdateSupplyRequestCommandValidator()
    {
        RuleFor(x => x.SupplyRequestId).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(SupplyRequestValidationCodes.RowVersionInvalidValue);
        RuleFor(x => x.Notes).MaximumLength(500).WithErrorCode(SupplyRequestValidationCodes.NotesTooLong);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.ItemsRequired);
        RuleFor(x => x.Items).Must(items => items is null || items.Where(i => i is not null && i.Id.HasValue).Select(i => i.Id).Distinct().Count() ==
            items.Count(i => i is not null && i.Id.HasValue)).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleFor(x => x.RemovedItemIds).Must((x, removed) => removed is null || removed.All(id => id != Guid.Empty) && removed.Distinct().Count() == removed.Count &&
                !(x.Items ?? []).Any(i => i?.Id is { } id && removed.Contains(id)))
            .WithMessage("Removed item identifiers must be distinct and not also be updated.").WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.Id).Must(id => id is null || id != Guid.Empty).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.ContractItemId).Must(id => id.HasValue && id != Guid.Empty).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QuantityNeeded).Must(q => q.HasValue && q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QualityCriteria).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.QualityCriteria).MaximumLength(1000).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.ResponseDeadline).NotNull().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.DeliveryDeadline).NotNull().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.MemberPurchasePrice).Must(p => p.HasValue && SupplyRequestItem.IsValidMemberPurchasePrice(p.Value))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.DowngradedMemberPrice).Must((x, p) => SupplyRequestItem.IsValidDowngradedPrice(p, x.MemberPurchasePrice))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.ServiceFeePerUnit).Must((x, fee) => SupplyRequestItem.IsValidServiceFee(fee, x.MemberPurchasePrice))
                .WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
            item.RuleFor(x => x.ResponseDeadline).Must((x, date) => date is null || x.DeliveryDeadline is null || date <= x.DeliveryDeadline)
                .WithErrorCode(SupplyRequestValidationCodes.ResponseDeadlineExceedsDelivery);
        }).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
    }
}
