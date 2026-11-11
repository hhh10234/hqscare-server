using System.Security.Cryptography;
using System.Text;

namespace HQSCare.Application.Common.Security;

public static class PasswordResetCodeBinding
{
    public static string Hash(Guid userId, byte[] rowVersion, string code)
    {
        // Email reuse and contact changes must not transfer or resurrect an issued credential.
        var material = $"password-reset\n{userId:N}\n{Convert.ToBase64String(rowVersion)}\n{code.Trim()}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}
