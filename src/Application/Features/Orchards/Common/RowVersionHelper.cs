namespace HQSCare.Application.Features.Orchards.Common;

public static class RowVersionHelper
{
    public const int RowVersionByteLength = 8;

    public static bool TryParse(string? base64, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(base64))
        {
            return false;
        }

        try
        {
            var decoded = Convert.FromBase64String(base64.Trim());
            if (decoded.Length != RowVersionByteLength)
            {
                return false;
            }

            bytes = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static byte[]? FromBase64(string? base64)
    {
        return TryParse(base64, out var bytes) ? bytes : null;
    }

    public static bool IsValidRowVersion(string? base64)
    {
        return TryParse(base64, out _);
    }

    public static string ToBase64(byte[]? rowVersion)
    {
        return rowVersion is { Length: > 0 } ? Convert.ToBase64String(rowVersion) : string.Empty;
    }
}
