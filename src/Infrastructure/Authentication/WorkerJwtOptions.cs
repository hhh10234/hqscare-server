namespace HQSCare.Infrastructure.Authentication;

/// <summary>
/// Configuration options for the three dedicated Worker Portal JWT bearer schemes.
/// </summary>
public sealed class WorkerJwtOptions
{
    public const string SectionName = "WorkerJwt";

    public string Issuer { get; set; } = string.Empty;

    public WorkerJwtSchemeOptions WorkerJoin { get; set; } = new();

    public WorkerJwtSchemeOptions WorkerRecovery { get; set; } = new();

    public WorkerJwtSchemeOptions WorkerTask { get; set; } = new();

    public List<string> EmergencyRejectedKids { get; set; } = [];
}

/// <summary>
/// Signing key and TTL configuration for an individual Worker Portal JWT scheme.
/// </summary>
public sealed class WorkerJwtSchemeOptions
{
    public string Audience { get; set; } = string.Empty;

    public int? LifetimeMinutes { get; set; }

    public int? LifetimeHours { get; set; }

    public string ActiveKid { get; set; } = string.Empty;

    public List<WorkerSigningKeyOptions> Keys { get; set; } = [];
}

/// <summary>
/// Key entry supporting active signing and bounded retiring-key verification windows.
/// </summary>
public sealed class WorkerSigningKeyOptions
{
    public string Kid { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public DateTimeOffset? RetireAtUtc { get; set; }
}
