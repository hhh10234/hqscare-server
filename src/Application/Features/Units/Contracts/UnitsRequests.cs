namespace HQSCare.Application.Features.Units.Contracts;

public sealed record CreateUnitRequest(string Code, string Name, string? Description,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null);

public sealed record CreateUnitByNameRequest(string Name, string? Description,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null);

public sealed record UpdateUnitRequest(string Name, string? Description, byte[] RowVersion,
    IReadOnlyList<InputProductLinkRequest>? InputProductLinks = null);

public sealed record UpdateUnitStatusRequest(bool? IsActive, byte[] RowVersion);

public sealed record InputProductLinkRequest(
    Guid InputProductId,
    bool? IsStockUnit,
    bool? IsPurchaseUnit,
    decimal? ConversionFactor,
    bool? IsDefaultPurchase);
