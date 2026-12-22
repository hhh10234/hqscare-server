using FluentValidation;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;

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

        InputProductRules.AddProductRules(
            this,
            x => x.ProductName,
            x => x.Category,
            x => x.PurchasePackage,
            x => x.Brand,
            x => x.Manufacturer,
            x => x.ActiveIngredient,
            x => x.RegistrationCode,
            x => x.VietGapPermittedStatus,
            x => x.PreHarvestIntervalDays,
            x => x.ReEntryIntervalHours,
            x => x.UsageRestrictionNote);
        UnitLinkRules.Add(this, x => x.UnitLinks);
    }
}
