using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;

public sealed class CreateSupplyRequestCommandValidator : AbstractValidator<CreateSupplyRequestCommand>
{
    public CreateSupplyRequestCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.RequestCode).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.RequestCodeRequired);
        RuleFor(x => x.RequestCode).MaximumLength(50).WithErrorCode(SupplyRequestValidationCodes.RequestCodeTooLong);
        RuleFor(x => x.Notes).MaximumLength(500).WithErrorCode(SupplyRequestValidationCodes.NotesTooLong);
        RuleFor(x => x.Items).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.ItemsRequired);
        RuleForEach(x => x.Items).NotNull().WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
        RuleForEach(x => x.Items).ChildRules(item =>
        {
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
                .WithMessage("Response deadline must not exceed delivery deadline.").WithErrorCode(SupplyRequestValidationCodes.ResponseDeadlineExceedsDelivery);
        }).WithErrorCode(SupplyRequestValidationCodes.ItemsInvalidValue);
    }
}
