using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Security;

/// <summary>
/// Generates, hashes, protects, and formats canonical 32-byte (43-char base64url) Worker Portal invitation tokens.
/// Binding taskId and invitation generation into Data Protection purpose isolates tokens across tasks and rotations.
/// </summary>
internal sealed class WorkerInvitationProtector(
    IDataProtectionProvider dataProtectionProvider,
    IConfiguration configuration) : IWorkerInvitationProtector
{
    private const string DefaultPortalBaseUrl = "https://app.hqscare.local/worker-portal";

    public string GenerateRawToken()
    {
        Span<byte> randomBytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(randomBytes);
        return WebEncoders.Base64UrlEncode(randomBytes);
    }

    public string HashToken(string rawToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawToken);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(hash);
    }

    public string ProtectToken(Guid taskId, int generation, string rawToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawToken);
        var protector = CreateProtector(taskId, generation);
        return protector.Protect(rawToken);
    }

    public string? UnprotectToken(Guid taskId, int generation, string protectedToken)
    {
        if (string.IsNullOrWhiteSpace(protectedToken))
        {
            return null;
        }

        try
        {
            var protector = CreateProtector(taskId, generation);
            return protector.Unprotect(protectedToken);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public string BuildInvitationUrl(string rawToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawToken);
        var configured = configuration["WorkerPortal:BaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configured) ? DefaultPortalBaseUrl : configured.Trim();
        return $"{baseUrl.TrimEnd('/')}#token={rawToken}";
    }

    private IDataProtector CreateProtector(Guid taskId, int generation) =>
        dataProtectionProvider.CreateProtector($"HQSCare.WorkerPortal.Invitation:v1:{taskId:N}:{generation}");
}
