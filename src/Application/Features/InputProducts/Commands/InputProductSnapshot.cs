using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputProducts.Commands;

// Shape of the ChangeHistory old/new values, shared so Create, Update and Delete record the same fields.
internal sealed record InputProductSnapshot(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    string Status,
    string? RegistrationCode,
    string VietGapPermittedStatus,
    int PreHarvestIntervalDays,
    int ReEntryIntervalHours,
    string? UsageRestrictionNote)
{
    public static InputProductSnapshot Of(InputProduct product) => new(
        product.ProductName,
        product.Category,
        product.PurchasePackage,
        product.Brand,
        product.Manufacturer,
        product.ActiveIngredient,
        product.Status.ToString(),
        product.RegistrationCode,
        product.VietGapPermittedStatus.ToString(),
        product.PreHarvestIntervalDays,
        product.ReEntryIntervalHours,
        product.UsageRestrictionNote);
}
