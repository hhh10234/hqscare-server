namespace HQSCare.Infrastructure.Storage;

internal sealed class ContractStorageOptions
{
    public string ServiceUri { get; set; } = string.Empty;
    public string Container { get; set; } = string.Empty;
    public string OwnedPrefix { get; set; } = string.Empty;
    public string CredentialMode { get; set; } = string.Empty;

    public void Validate()
    {
        if (!Uri.TryCreate(ServiceUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" || !uri.IsDefaultPort)
        {
            throw new InvalidOperationException("ContractStorage:ServiceUri must be an HTTPS Azure Blob service endpoint without credentials or paths.");
        }
        if (string.IsNullOrWhiteSpace(Container) || Container.Length is < 3 or > 63 ||
            Container.Any(c => !(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
        {
            throw new InvalidOperationException("ContractStorage:Container must name an explicitly configured private container.");
        }
        if (string.IsNullOrWhiteSpace(OwnedPrefix) || !OwnedPrefix.EndsWith('/') || OwnedPrefix.StartsWith('/') ||
            OwnedPrefix.Contains("..", StringComparison.Ordinal) || OwnedPrefix.Contains('\\') || OwnedPrefix.Length > 100)
        {
            throw new InvalidOperationException("ContractStorage:OwnedPrefix must be a bounded relative object prefix ending in a slash.");
        }
        if (CredentialMode is not ("AzureCli" or "ManagedIdentity" or "Environment"))
        {
            throw new InvalidOperationException("ContractStorage:CredentialMode must explicitly select AzureCli, ManagedIdentity, or Environment.");
        }
    }
}
