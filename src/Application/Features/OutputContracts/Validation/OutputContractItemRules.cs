using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.OutputContracts.Validation;

internal static class OutputContractItemRules
{
    // Checked by the handlers, because an amendment leaves an item alone when it changes neither its unit nor its dates.
    public static Error? CheckUnitAndExpiry(int index, Guid? unitId, DateOnly? deliveryDeadline, DateOnly expiryDate, OutputContractReferences references)
    {
        if (unitId is { } unit && references.UnitCodes?.GetValueOrDefault(unit) is { } code && HarvestMassUnit.GetConversionFactor(code) is null)
        {
            return ValidationError.FromItems([new ValidationErrorItem($"items[{index}].unitId", OutputContractValidationCodes.ItemsUnitNotMass,
                "The unit must be kg, quintal or tonne.")]);
        }
        return deliveryDeadline > expiryDate
            ? ValidationError.FromItems([new ValidationErrorItem($"items[{index}].deliveryDeadline", OutputContractValidationCodes.DeliveryDeadlineExceedsExpiry,
                "Delivery deadline must not be after the contract expires.")])
            : null;
    }

    // GBR-163: the quantity takes as many decimals as its unit allows.
    public static Error? CheckQuantity(int index, Guid unitId, decimal quantity, OutputContractReferences references) =>
        references.UnitCodes?.GetValueOrDefault(unitId) is { } code && !SupplyQuantity.HasValidScale(quantity, code)
            ? ValidationError.FromItems([new ValidationErrorItem($"items[{index}].requiredQuantity", OutputContractValidationCodes.ItemsInvalidValue,
                "Use at most two decimals for kg and quintal, three for tonne.")])
            : null;

    public static void Register<TItem>(
        AbstractValidator<TItem> validator,
        Expression<Func<TItem, Guid?>> fruitTypeId,
        Expression<Func<TItem, Guid?>> unitId,
        Expression<Func<TItem, Guid?>> varietyId,
        Expression<Func<TItem, string?>> qualityCriteria,
        Expression<Func<TItem, decimal?>> requiredQuantity,
        Expression<Func<TItem, decimal?>> agreedUnitPrice,
        Expression<Func<TItem, DateOnly?>> deliveryDeadline,
        Expression<Func<TItem, decimal>> tolerancePercent)
    {
        validator.RuleFor(fruitTypeId).Must(id => id.HasValue && id.Value != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(unitId).Must(id => id.HasValue && id.Value != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(varietyId).Must(id => id is null || id != Guid.Empty).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        validator.RuleFor(qualityCriteria).NotEmpty().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(qualityCriteria).MaximumLength(1000).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        validator.RuleFor(requiredQuantity).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(requiredQuantity).Must(q => q is null || q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
            .WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        validator.RuleFor(agreedUnitPrice).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(agreedUnitPrice).Must(p => p is null || p >= 0 && p <= 9_999_999_999_999_999.99m && decimal.Round(p.Value, 2) == p)
            .WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        validator.RuleFor(deliveryDeadline).NotNull().WithErrorCode(OutputContractValidationCodes.ItemsRequiredField);
        validator.RuleFor(tolerancePercent).Must(p => p is >= 0m and <= ContractItem.MaxTolerancePercent && decimal.Round(p, 2) == p)
            .WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
    }
}
