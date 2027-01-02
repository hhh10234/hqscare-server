namespace HQSCare.Domain.ValueObjects;

// GBR-163: quantities of a contract and its supply are exact to one kilogram or finer, and no finer than a scale can show:
// two decimals for kg and quintal, three for a tonne. Quantities stored earlier with more decimals stay as they are.
public static class SupplyQuantity
{
    private const int TonneDecimals = 3;
    private const int OtherDecimals = 2;

    // For inputs that do not carry their unit: the widest scale any unit allows.
    public static bool HasValidScale(decimal quantity) => decimal.Round(quantity, TonneDecimals) == quantity;

    public static bool HasValidScale(decimal quantity, string? unitCode) => decimal.Round(quantity,
        HarvestMassUnit.GetConversionFactor(unitCode) == HarvestMassUnit.TanConversionFactor ? TonneDecimals : OtherDecimals) == quantity;
}
