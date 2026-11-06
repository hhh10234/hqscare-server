using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;

public sealed record CreateInputProductCommand(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient) : ICommand<Result<CreateInputProductResponseDto>>;
