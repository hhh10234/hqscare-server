namespace HQSCare.Application.Features.InputProducts.Common;

public sealed record ProductUnitChoice(
    Guid Id, bool IsStockUnit, bool IsPurchaseUnit, decimal? ConversionFactor, bool IsDefaultPurchase);
