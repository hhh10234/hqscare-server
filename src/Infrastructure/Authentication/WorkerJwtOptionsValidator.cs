using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Authentication;

/// <summary>
/// Validates startup Worker Portal JWT options: distinct Issuer/Audience from owner JWT,
/// valid active signing key IDs, positive TTLs, and minimum 256-bit HMAC key strength.
/// </summary>
internal sealed class WorkerJwtOptionsValidator(IOptions<JwtOptions> ownerJwtOptions) : IValidateOptions<WorkerJwtOptions>
{
    private const int MinimumKeyBytes = 32;

    public ValidateOptionsResult Validate(string? name, WorkerJwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        var ownerJwt = ownerJwtOptions.Value;

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("WorkerJwt:Issuer is required.");
        }
        else if (!string.IsNullOrWhiteSpace(ownerJwt.Issuer)
            && string.Equals(options.Issuer.Trim(), ownerJwt.Issuer.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("WorkerJwt:Issuer must be distinct from the owner Jwt:Issuer.");
        }

        ValidateScheme(WorkerPortalSchemes.WorkerJoin, options.WorkerJoin, ownerJwt.Audience, failures);
        ValidateScheme(WorkerPortalSchemes.WorkerRecovery, options.WorkerRecovery, ownerJwt.Audience, failures);
        ValidateScheme(WorkerPortalSchemes.WorkerTask, options.WorkerTask, ownerJwt.Audience, failures);

        var audiences = new[]
        {
            options.WorkerJoin.Audience?.Trim(),
            options.WorkerRecovery.Audience?.Trim(),
            options.WorkerTask.Audience?.Trim(),
        };

        if (audiences.All(a => !string.IsNullOrWhiteSpace(a))
            && audiences.Distinct(StringComparer.OrdinalIgnoreCase).Count() != audiences.Length)
        {
            failures.Add("WorkerJwt scheme audiences must be distinct across WorkerJoin, WorkerRecovery, and WorkerTask.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    private static void ValidateScheme(
        string schemeName,
        WorkerJwtSchemeOptions scheme,
        string ownerAudience,
        List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(scheme.Audience))
        {
            failures.Add($"WorkerJwt:{schemeName}:Audience is required.");
        }
        else if (!string.IsNullOrWhiteSpace(ownerAudience)
            && string.Equals(scheme.Audience.Trim(), ownerAudience.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            failures.Add($"WorkerJwt:{schemeName}:Audience must be distinct from the owner Jwt:Audience.");
        }

        var hasValidLifetime = (scheme.LifetimeMinutes ?? 0) > 0 || (scheme.LifetimeHours ?? 0) > 0;
        if (!hasValidLifetime)
        {
            failures.Add($"WorkerJwt:{schemeName} must configure a positive LifetimeMinutes or LifetimeHours.");
        }

        if (string.IsNullOrWhiteSpace(scheme.ActiveKid))
        {
            failures.Add($"WorkerJwt:{schemeName}:ActiveKid is required.");
        }

        if (scheme.Keys.Count == 0)
        {
            failures.Add($"WorkerJwt:{schemeName}:Keys must contain at least one signing key.");
            return;
        }

        var seenKids = new HashSet<string>(StringComparer.Ordinal);
        WorkerSigningKeyOptions? activeKey = null;

        foreach (var entry in scheme.Keys)
        {
            if (string.IsNullOrWhiteSpace(entry.Kid))
            {
                failures.Add($"WorkerJwt:{schemeName}:Keys contains an entry with an empty Kid.");
                continue;
            }

            if (!seenKids.Add(entry.Kid))
            {
                failures.Add($"WorkerJwt:{schemeName}:Keys contains duplicate Kid '{entry.Kid}'.");
            }

            if (string.Equals(entry.Kid, scheme.ActiveKid, StringComparison.Ordinal))
            {
                activeKey = entry;
            }

            if (!TryDecodeKeyBytes(entry.Key, out var keyBytes) || keyBytes.Length < MinimumKeyBytes)
            {
                failures.Add(
                    $"WorkerJwt:{schemeName}:Keys['{entry.Kid}'] must be a valid base64 key of at least 256 bits (32 bytes).");
            }
        }

        if (!string.IsNullOrWhiteSpace(scheme.ActiveKid) && activeKey is null)
        {
            failures.Add($"WorkerJwt:{schemeName}:ActiveKid '{scheme.ActiveKid}' was not found in Keys.");
        }
    }

    private static bool TryDecodeKeyBytes(string? base64Key, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(base64Key))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(base64Key);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
