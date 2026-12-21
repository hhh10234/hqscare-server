using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Contracts;

public sealed record CreateInputProductResponse(Guid Id);

public sealed record InputProductResponse(
    Guid Id,
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    MasterDataStatus Status,
    byte[] RowVersion,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null)
{
    public IReadOnlyList<UnitLinkResponse> UnitLinks { get; init; } = [];
}

public sealed record UnitLinkResponse(
    Guid UnitId,
    bool IsStockUnit,
    bool IsPurchaseUnit,
    decimal? ConversionFactor,
    bool IsDefaultPurchase,
    string UnitName,
    MasterDataStatus Status);
