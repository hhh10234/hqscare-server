namespace HQSCare.Api.Controllers;

public sealed record CreateLocalMaterialRequest(
    string ItemName,
    Guid StockUnitId,
    decimal? ConversionFactor = 1.0m,
    string? PurchasePackage = null);

public sealed record CreateLocalToolRequest(
    string ItemName,
    Guid StockUnitId);
