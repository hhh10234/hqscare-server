namespace HQSCare.Api.Controllers;

public sealed record UpdateInputProductRequest(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    byte[] RowVersion);
