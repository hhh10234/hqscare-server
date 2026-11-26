using System.Security.Cryptography;
using System.Text;

namespace HQSCare.Application.Common.Security;

public static class AccessResetToken
{
    private const int RandomBytes = 32;

    // "{userId:N}.{base64url}": the account id lets the store keep one challenge per account; the random part is the secret.
    public static string Create(Guid userId)
        => $"{userId:N}.{Base64UrlEncode(RandomNumberGenerator.GetBytes(RandomBytes))}";

    public static bool TryParse(string? token, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        var parts = token.Split('.');
        return parts.Length == 2
            && parts[0].Length == 32
            && Guid.TryParseExact(parts[0], "N", out userId)
            && parts[1].Length == 43
            && parts[1].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("access-reset\n" + token)));

    // A link stops working once the password changes by any other path.
    public static string Binding(string passwordHash)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("access-reset-binding\n" + passwordHash)));

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
