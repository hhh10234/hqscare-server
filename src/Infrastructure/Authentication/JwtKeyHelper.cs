namespace HQSCare.Infrastructure.Authentication;

internal static class JwtKeyHelper
{
    public const int MinimumKeyBytes = 32;

    public static JwtKeyDecodeStatus TryDecodeKey(string? base64Key, out byte[] keyBytes)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
        {
            keyBytes = [];
            return JwtKeyDecodeStatus.Missing;
        }

        try
        {
            keyBytes = Convert.FromBase64String(base64Key);
            if (keyBytes.Length < MinimumKeyBytes)
            {
                return JwtKeyDecodeStatus.TooShort;
            }

            return JwtKeyDecodeStatus.Success;
        }
        catch (FormatException)
        {
            keyBytes = [];
            return JwtKeyDecodeStatus.InvalidBase64;
        }
    }
}
