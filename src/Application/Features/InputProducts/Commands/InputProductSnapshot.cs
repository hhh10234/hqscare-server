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
    string Status)
{
    public static InputProductSnapshot Of(InputProduct product) => new(
        product.ProductName,
        product.Category,
        product.PurchasePackage,
        product.Brand,
        product.Manufacturer,
        product.ActiveIngredient,
        product.Status.ToString());
}
