using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units.Contracts;

public sealed record CreateUnitResponse(Guid Id);

public sealed record UnitResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion)
{
    public IReadOnlyList<InputProductLinkResponse> InputProductLinks { get; init; } = [];
}

public sealed record UnitNameOptionResponse(
    Guid Id,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion)
{
    public IReadOnlyList<InputProductLinkResponse> InputProductLinks { get; init; } = [];
}

public sealed record InputProductLinkResponse(
    Guid InputProductId,
    bool IsStockUnit,
    bool IsPurchaseUnit,
    decimal? ConversionFactor,
    bool IsDefaultPurchase,
    string ProductName,
    MasterDataStatus Status);
