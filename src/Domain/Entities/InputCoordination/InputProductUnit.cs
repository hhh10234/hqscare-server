using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class InputProductUnit
{
    private InputProductUnit()
    {
    }

    public Guid InputProductId { get; private set; }
    public Guid UnitId { get; private set; }
    public bool IsStockUnit { get; private set; }
    public bool IsPurchaseUnit { get; private set; }
    public decimal? ConversionFactor { get; private set; }
    public bool IsDefaultPurchase { get; private set; }
    public InputProduct InputProduct { get; private set; } = null!;
    public Unit Unit { get; private set; } = null!;

    public static Result<InputProductUnit> Create(
        Guid productId, Guid unitId, bool stock, bool purchase, decimal? factor, bool preferred)
    {
        var validFactor = stock ? factor == 1m
            : purchase ? factor is > 0m and < 100_000_000_000_000m && decimal.Round(factor.Value, 4) == factor
            : factor is null;
        if (productId == Guid.Empty || unitId == Guid.Empty || !validFactor || (preferred && !purchase))
        {
            return Result.Failure<InputProductUnit>(ProductUnitErrors.InvalidConfiguration);
        }

        return Result.Success(new InputProductUnit
        {
            InputProductId = productId,
            UnitId = unitId,
            IsStockUnit = stock,
            IsPurchaseUnit = purchase,
            ConversionFactor = factor,
            IsDefaultPurchase = preferred
        });
    }

    public bool HasSameRoles(InputProductUnit other) =>
        IsStockUnit == other.IsStockUnit && IsPurchaseUnit == other.IsPurchaseUnit
        && ConversionFactor == other.ConversionFactor && IsDefaultPurchase == other.IsDefaultPurchase;
}
