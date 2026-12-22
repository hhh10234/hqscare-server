using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Contracts;

public sealed record CreateInputProductRequest(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null,
    IReadOnlyList<UnitLinkRequest>? UnitLinks = null);

public sealed record UpdateInputProductRequest(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    byte[] RowVersion,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null,
    IReadOnlyList<UnitLinkRequest>? UnitLinks = null);

public sealed record UpdateInputProductStatusRequest(bool? IsActive, byte[] RowVersion);

public sealed record UnitLinkRequest(
    Guid UnitId,
    bool? IsStockUnit,
    bool? IsPurchaseUnit,
    decimal? ConversionFactor,
    bool? IsDefaultPurchase);
