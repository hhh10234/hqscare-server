namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Configuration options for <see cref="LocalFileStorage"/>.
/// BasePath must be configured to resolve outside the webroot directory.
/// </summary>
public sealed class LocalFileStorageOptions
{
    /// <summary>
    /// Configuration section key in appsettings.
    /// </summary>
    public const string SectionName = "LocalFileStorage";

    /// <summary>
    /// Base physical directory path for stored blobs. Must resolve outside webroot.
    /// </summary>
    public string BasePath { get; set; } = "storage";

    /// <summary>
    /// Host webroot physical directory path for boundary isolation validation.
    /// Configured via host environment registration in dependency injection.
    /// </summary>
    public string? WebRootPath { get; set; }
}
