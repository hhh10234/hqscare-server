namespace HQSCare.Application.Features.Inspections.Common;

internal static class WireEnumParser
{
    public static bool IsExactEnumName<TEnum>(string? value) where TEnum : struct, Enum =>
        TryParseExact<TEnum>(value, out _);

    public static bool TryParseExact<TEnum>(string? value, out TEnum parsed) where TEnum : struct, Enum
    {
        parsed = default;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var name in Enum.GetNames<TEnum>())
        {
            if (string.Equals(name, value, StringComparison.Ordinal))
            {
                parsed = Enum.Parse<TEnum>(name, ignoreCase: false);
                return true;
            }
        }

        return false;
    }
}
