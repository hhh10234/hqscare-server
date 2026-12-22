using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Validation;

internal static class InputProductRules
{
    // These limits mirror the aggregate guards so invalid input receives a validation response.
    internal static void AddProductRules<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, string>> productName,
        Expression<Func<T, string>> category,
        Expression<Func<T, string>> purchasePackage,
        Expression<Func<T, string?>> brand,
        Expression<Func<T, string?>> manufacturer,
        Expression<Func<T, string?>> activeIngredient,
        Expression<Func<T, string?>> registrationCode,
        Expression<Func<T, VietGapPermittedStatus>> vietGapPermittedStatus,
        Expression<Func<T, int>> preHarvestIntervalDays,
        Expression<Func<T, int>> reEntryIntervalHours,
        Expression<Func<T, string?>> usageRestrictionNote)
    {
        validator.RuleFor(productName).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.ProductNameRequired)
            .WithMessage("Product name is required.");
        validator.RuleFor(productName)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxProductNameLength)
            .WithErrorCode(InputProductValidationCodes.ProductNameTooLong)
            .WithMessage($"Product name must not exceed {InputProduct.MaxProductNameLength} characters.");

        validator.RuleFor(category).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.CategoryRequired)
            .WithMessage("Category is required.");
        validator.RuleFor(category)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxCategoryLength)
            .WithErrorCode(InputProductValidationCodes.CategoryTooLong)
            .WithMessage($"Category must not exceed {InputProduct.MaxCategoryLength} characters.");

        validator.RuleFor(purchasePackage).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.PurchasePackageRequired)
            .WithMessage("Purchase package is required.");
        validator.RuleFor(purchasePackage)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxPurchasePackageLength)
            .WithErrorCode(InputProductValidationCodes.PurchasePackageTooLong)
            .WithMessage($"Purchase package must not exceed {InputProduct.MaxPurchasePackageLength} characters.");

        validator.RuleFor(brand)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxBrandLength)
            .WithErrorCode(InputProductValidationCodes.BrandTooLong)
            .WithMessage($"Brand must not exceed {InputProduct.MaxBrandLength} characters.");

        validator.RuleFor(manufacturer)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxManufacturerLength)
            .WithErrorCode(InputProductValidationCodes.ManufacturerTooLong)
            .WithMessage($"Manufacturer must not exceed {InputProduct.MaxManufacturerLength} characters.");

        validator.RuleFor(activeIngredient)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxActiveIngredientLength)
            .WithErrorCode(InputProductValidationCodes.ActiveIngredientTooLong)
            .WithMessage($"Active ingredient must not exceed {InputProduct.MaxActiveIngredientLength} characters.");

        validator.RuleFor(registrationCode)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxRegistrationCodeLength)
            .WithErrorCode(InputProductValidationCodes.RegistrationCodeTooLong)
            .WithMessage($"Registration code must not exceed {InputProduct.MaxRegistrationCodeLength} characters.");

        validator.RuleFor(vietGapPermittedStatus)
            .IsInEnum()
            .WithErrorCode(InputProductValidationCodes.VietGapPermittedStatusInvalidValue)
            .WithMessage("VietGAP permitted status is invalid.");

        validator.RuleFor(preHarvestIntervalDays)
            .GreaterThanOrEqualTo(0)
            .WithErrorCode(InputProductValidationCodes.PreHarvestIntervalDaysNegative)
            .WithMessage("Pre-harvest interval days cannot be negative.");

        validator.RuleFor(reEntryIntervalHours)
            .GreaterThanOrEqualTo(0)
            .WithErrorCode(InputProductValidationCodes.ReEntryIntervalHoursNegative)
            .WithMessage("Re-entry interval hours cannot be negative.");

        validator.RuleFor(usageRestrictionNote)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxUsageRestrictionNoteLength)
            .WithErrorCode(InputProductValidationCodes.UsageRestrictionNoteTooLong)
            .WithMessage($"Usage restriction note must not exceed {InputProduct.MaxUsageRestrictionNoteLength} characters.");
    }
}
