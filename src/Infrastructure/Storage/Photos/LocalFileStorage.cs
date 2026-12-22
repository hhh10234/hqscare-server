using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Local disk file storage implementation of <see cref="IFileStorage"/> for development and testing environments.
/// Enforces lexical root boundary containment, write-once create-only semantics, concurrent reading,
/// missing-only error semantics, outside-webroot isolation, and fail-closed writer termination fencing.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _normalizedRoot;

    internal string RootPath => _normalizedRoot;

    public LocalFileStorage(IOptions<LocalFileStorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configuredPath = options.Value?.BasePath;
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new ArgumentException("LocalFileStorage BasePath must be configured.", nameof(options));
        }

        var fullPath = NormalizeDirectoryPath(configuredPath);

        // Validate outside host webroot requirement if host webroot path is configured
        ValidateOutsideWebroot(fullPath, options.Value?.WebRootPath);

        _normalizedRoot = fullPath;
    }

    private static string NormalizeDirectoryPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!fullPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
            !fullPath.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
        {
            fullPath += Path.DirectorySeparatorChar;
        }

        return fullPath;
    }

    private static void ValidateOutsideWebroot(string fullBasePath, string? configuredWebRoot)
    {
        if (string.IsNullOrWhiteSpace(configuredWebRoot))
        {
            return;
        }

        var normalizedWebRoot = NormalizeDirectoryPath(configuredWebRoot);
        if (fullBasePath.StartsWith(normalizedWebRoot, StringComparison.OrdinalIgnoreCase) ||
            normalizedWebRoot.StartsWith(fullBasePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "LocalFileStorage BasePath must resolve outside the webroot directory.");
        }
    }

    private string ResolveAndValidatePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException("Storage key must not be null or empty.", nameof(storageKey));
        }

        if (Path.IsPathRooted(storageKey) || storageKey.Contains(':'))
        {
            throw new ArgumentException(
                "Storage key must be a relative path and must not contain volume colons or rooted paths.",
                nameof(storageKey));
        }

        var combinedPath = Path.GetFullPath(Path.Combine(_normalizedRoot, storageKey));

        // Enforce strict lexical root boundary containment (preventing sibling-prefix escapes)
        if (!combinedPath.StartsWith(_normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Storage key attempts directory traversal outside the normalized root boundary.",
                nameof(storageKey));
        }

        return combinedPath;
    }

    public async Task<string> UploadAsync(
        Stream content,
        string storageKey,
        string contentType,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ct.ThrowIfCancellationRequested();

        var physicalPath = ResolveAndValidatePath(storageKey);

        var directory = Path.GetDirectoryName(physicalPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Create-only write-once invariant: FileMode.CreateNew throws IOException if file exists
        await using var fileStream = new FileStream(
            physicalPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        await content.CopyToAsync(fileStream, ct).ConfigureAwait(false);

        return storageKey;
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var physicalPath = ResolveAndValidatePath(storageKey);

        try
        {
            var fileStream = new FileStream(
                physicalPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);

            return Task.FromResult<Stream>(fileStream);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new FileNotFoundException(
                $"Physical storage parent directory was not found for blob '{storageKey}'.",
                storageKey,
                ex);
        }
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var physicalPath = ResolveAndValidatePath(storageKey);

        try
        {
            var attributes = File.GetAttributes(physicalPath);
            return Task.FromResult(!attributes.HasFlag(FileAttributes.Directory));
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult(false);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult(false);
        }
    }

    public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var physicalPath = ResolveAndValidatePath(storageKey);

        try
        {
            _ = File.GetAttributes(physicalPath);
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult(false);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult(false);
        }

        try
        {
            File.Delete(physicalPath);
            return Task.FromResult(true);
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult(false);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult(false);
        }
    }

    public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(
        string storageKey,
        Guid attemptKey,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        _ = ResolveAndValidatePath(storageKey);

        // Fail-closed writer fencing for LocalFileStorage:
        // Local provider cannot confirm kernel-level durable process interruption,
        // so it always returns Ambiguous to prevent unverified quota refund or physical purge.
        return Task.FromResult(StorageTerminationResult.Ambiguous);
    }
}
