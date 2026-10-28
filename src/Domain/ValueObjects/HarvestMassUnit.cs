using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.ValueObjects;

public static class HarvestMassUnit
{
    public const string KgCode = "KG";
    public const string TaCode = "TA";
    public const string TanCode = "TAN";

    public const decimal KgConversionFactor = 1.0m;
    public const decimal TaConversionFactor = 100.0m;
    public const decimal TanConversionFactor = 1000.0m;

    public const decimal MaxAllowedQuantity = 99_999_999_999_999.9999m;

    public const decimal MaxEnteredKg = MaxAllowedQuantity;
    public const decimal MaxEnteredTa = 999_999_999_999.9999m;
    public const decimal MaxEnteredTan = 99_999_999_999.9999m;

    public static bool IsValidUnitCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var normalized = code.Trim().ToUpperInvariant();
        return normalized is KgCode or TaCode or TanCode;
    }

    public static decimal? GetConversionFactor(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        return code.Trim().ToUpperInvariant() switch
        {
            KgCode => KgConversionFactor,
            TaCode => TaConversionFactor,
            TanCode => TanConversionFactor,
            _ => null
        };
    }

    public static decimal? GetMaxEnteredQuantity(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        return code.Trim().ToUpperInvariant() switch
        {
            KgCode => MaxEnteredKg,
            TaCode => MaxEnteredTa,
            TanCode => MaxEnteredTan,
            _ => null
        };
    }

    public static bool HasValidScale(decimal value, int maxScale = 4)
    {
        return value == decimal.Round(value, maxScale);
    }

    public static Result<decimal> NormalizeToKg(string unitCode, decimal enteredQuantity)
    {
        var factor = GetConversionFactor(unitCode);
        if (factor is null)
        {
            return Result.Failure<decimal>(HarvestRecordErrors.InvalidMassUnit);
        }

        if (enteredQuantity <= 0m)
        {
            return Result.Failure<decimal>(HarvestRecordErrors.EnteredQuantityMustBePositive);
        }

        if (!HasValidScale(enteredQuantity, 4))
        {
            return Result.Failure<decimal>(HarvestRecordErrors.EnteredQuantityScaleExceeded);
        }

        if (enteredQuantity > MaxAllowedQuantity)
        {
            return Result.Failure<decimal>(HarvestRecordErrors.EnteredQuantityExceedsAllowedRange);
        }

        var maxEntered = GetMaxEnteredQuantity(unitCode);
        if (maxEntered.HasValue && enteredQuantity > maxEntered.Value)
        {
            return Result.Failure<decimal>(HarvestRecordErrors.NormalizedQuantityOverflow);
        }

        var normalized = enteredQuantity * factor.Value;
        if (normalized > MaxAllowedQuantity)
        {
            return Result.Failure<decimal>(HarvestRecordErrors.NormalizedQuantityOverflow);
        }

        return Result.Success(normalized);
    }

    public static Result<decimal> CalculateSafeTotal(IEnumerable<decimal> quantities, decimal? discardedQuantity)
    {
        decimal sum = 0m;

        foreach (var q in quantities)
        {
            if (q < 0m)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.GradeQuantityMustBePositive);
            }

            if (decimal.MaxValue - sum < q)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.AccumulationOverflow);
            }

            sum += q;
        }

        if (discardedQuantity.HasValue && discardedQuantity.Value > 0m)
        {
            if (decimal.MaxValue - sum < discardedQuantity.Value)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.AccumulationOverflow);
            }

            sum += discardedQuantity.Value;
        }

        return Result.Success(sum);
    }
}
