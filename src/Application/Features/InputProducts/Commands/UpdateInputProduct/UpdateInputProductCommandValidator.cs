using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;

// Every text limit mirrors the guard in InputProduct.Update, which throws ArgumentException: a missing rule here would
// turn bad input into a 500 instead of a 400.
internal sealed class UpdateInputProductCommandValidator : AbstractValidator<UpdateInputProductCommand>
{
    public UpdateInputProductCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.IdRequired)
            .WithMessage("Input product identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(InputProductValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.ProductName).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.ProductNameRequired)
            .WithMessage("Product name is required.");
        RuleFor(x => x.ProductName)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxProductNameLength)
            .WithErrorCode(InputProductValidationCodes.ProductNameTooLong)
            .WithMessage($"Product name must not exceed {InputProduct.MaxProductNameLength} characters.");

        RuleFor(x => x.Category).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.CategoryRequired)
            .WithMessage("Category is required.");
        RuleFor(x => x.Category)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxCategoryLength)
            .WithErrorCode(InputProductValidationCodes.CategoryTooLong)
            .WithMessage($"Category must not exceed {InputProduct.MaxCategoryLength} characters.");

        RuleFor(x => x.PurchasePackage).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.PurchasePackageRequired)
            .WithMessage("Purchase package is required.");
        RuleFor(x => x.PurchasePackage)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxPurchasePackageLength)
            .WithErrorCode(InputProductValidationCodes.PurchasePackageTooLong)
            .WithMessage($"Purchase package must not exceed {InputProduct.MaxPurchasePackageLength} characters.");

        RuleFor(x => x.Brand)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxBrandLength)
            .WithErrorCode(InputProductValidationCodes.BrandTooLong)
            .WithMessage($"Brand must not exceed {InputProduct.MaxBrandLength} characters.");

        RuleFor(x => x.Manufacturer)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxManufacturerLength)
            .WithErrorCode(InputProductValidationCodes.ManufacturerTooLong)
            .WithMessage($"Manufacturer must not exceed {InputProduct.MaxManufacturerLength} characters.");

        RuleFor(x => x.ActiveIngredient)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxActiveIngredientLength)
            .WithErrorCode(InputProductValidationCodes.ActiveIngredientTooLong)
            .WithMessage($"Active ingredient must not exceed {InputProduct.MaxActiveIngredientLength} characters.");

        RuleFor(x => x.RegistrationCode)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxRegistrationCodeLength)
            .WithErrorCode(InputProductValidationCodes.RegistrationCodeTooLong)
            .WithMessage($"Registration code must not exceed {InputProduct.MaxRegistrationCodeLength} characters.");

        RuleFor(x => x.VietGapPermittedStatus)
            .IsInEnum()
            .WithErrorCode(InputProductValidationCodes.VietGapPermittedStatusInvalidValue)
            .WithMessage("VietGAP permitted status is invalid.");

        RuleFor(x => x.PreHarvestIntervalDays)
            .GreaterThanOrEqualTo(0)
            .WithErrorCode(InputProductValidationCodes.PreHarvestIntervalDaysNegative)
            .WithMessage("Pre-harvest interval days cannot be negative.");

        RuleFor(x => x.ReEntryIntervalHours)
            .GreaterThanOrEqualTo(0)
            .WithErrorCode(InputProductValidationCodes.ReEntryIntervalHoursNegative)
            .WithMessage("Re-entry interval hours cannot be negative.");

        RuleFor(x => x.UsageRestrictionNote)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxUsageRestrictionNoteLength)
            .WithErrorCode(InputProductValidationCodes.UsageRestrictionNoteTooLong)
            .WithMessage($"Usage restriction note must not exceed {InputProduct.MaxUsageRestrictionNoteLength} characters.");
    }
}
