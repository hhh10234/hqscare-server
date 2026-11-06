using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;

public sealed record UpdateInputProductCommand(
    Guid Id,
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    byte[] RowVersion) : ICommand;
