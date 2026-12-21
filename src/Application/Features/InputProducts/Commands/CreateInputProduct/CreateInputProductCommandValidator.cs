using FluentValidation;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;

internal sealed class CreateInputProductCommandValidator : AbstractValidator<CreateInputProductCommand>
{
    public CreateInputProductCommandValidator()
    {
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
