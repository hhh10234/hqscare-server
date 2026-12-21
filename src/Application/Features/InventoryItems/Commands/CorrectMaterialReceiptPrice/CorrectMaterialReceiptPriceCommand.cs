using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.Features.InventoryItems.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Commands.CorrectMaterialReceiptPrice;

public sealed record CorrectMaterialReceiptPriceCommand(Guid OrchardId, Guid ItemId, Guid ReceiptId,
    decimal PackagePrice, string Reason, byte[] RowVersion) : ICommand<Result>;

internal sealed class CorrectMaterialReceiptPriceCommandValidator : AbstractValidator<CorrectMaterialReceiptPriceCommand>
{
    public CorrectMaterialReceiptPriceCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
        RuleFor(x => x.ItemId).NotEmpty().WithErrorCode(InventoryItemValidationCodes.ItemIdRequired);
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat)
            .Must(version => version is { Length: 8 })
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat);
        RuleFor(x => x.PackagePrice).Must(price => price > 0 && price <= MaterialStockReceiptRules.MaxDecimal184
            && decimal.Round(price, 4) == price).WithErrorCode(InventoryItemValidationCodes.PackagePriceOutOfRange);
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(InventoryItemValidationCodes.ReasonInvalidValue)
            .Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
            .WithErrorCode(InventoryItemValidationCodes.ReasonInvalidValue);
    }
}
