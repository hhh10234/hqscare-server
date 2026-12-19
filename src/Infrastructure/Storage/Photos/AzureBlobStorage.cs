using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Configuration options for <see cref="AzureBlobStorage"/>.
/// </summary>
public sealed class AzureBlobStorageOptions
{
    public const string SectionName = "AzureBlobStorage";

    public string ServiceUri { get; set; } = string.Empty;

    public string ContainerName { get; set; } = string.Empty;
}

/// <summary>
/// Azure Blob Storage implementation of <see cref="IFileStorage"/> enforcing write-once create-only semantics
/// (<see cref="ETag.All"/>), lexical traversal guards, strict 404 vs outage exception differentiation,
/// and fail-closed writer termination fencing (<see cref="StorageTerminationResult.Ambiguous"/> per SPEC §5.2 DATA-06).
/// </summary>
public sealed class AzureBlobStorage : IFileStorage
{
    private readonly BlobContainerClient _containerClient;

    public AzureBlobStorage(BlobContainerClient containerClient)
    {
        ArgumentNullException.ThrowIfNull(containerClient);
        _containerClient = containerClient;
    }

    public AzureBlobStorage(IOptions<AzureBlobStorageOptions> options)
        : this(options, new DefaultAzureCredential())
    {
    }

    public AzureBlobStorage(IOptions<AzureBlobStorageOptions> options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);

        var value = options.Value;
        if (value is null || string.IsNullOrWhiteSpace(value.ServiceUri))
        {
            throw new ArgumentException("AzureBlobStorage ServiceUri must be configured.", nameof(options));
        }

        if (!Uri.TryCreate(value.ServiceUri.Trim(), UriKind.Absolute, out var serviceUri))
        {
            throw new ArgumentException("AzureBlobStorage ServiceUri must be a valid absolute URI.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(value.ContainerName))
        {
            throw new ArgumentException("AzureBlobStorage ContainerName must be configured.", nameof(options));
        }

        var serviceClient = new BlobServiceClient(serviceUri, credential);
        _containerClient = serviceClient.GetBlobContainerClient(value.ContainerName.Trim());
    }

    public async Task<string> UploadAsync(
        Stream content,
        string storageKey,
        string contentType,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Content type must not be empty.", nameof(contentType));
        }

        var normalizedKey = ValidateAndNormalizeStorageKey(storageKey);
        var blobClient = _containerClient.GetBlobClient(normalizedKey);
        var uploadOptions = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType.Trim() },
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
        };

        try
        {
            await blobClient.UploadAsync(content, uploadOptions, ct);
            return normalizedKey;
        }
        catch (RequestFailedException ex) when (ex.Status == 409 || string.Equals(ex.ErrorCode, "BlobAlreadyExists", StringComparison.Ordinal))
        {
            throw new IOException($"Blob '{normalizedKey}' already exists.", ex);
        }
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var normalizedKey = ValidateAndNormalizeStorageKey(storageKey);
        var blobClient = _containerClient.GetBlobClient(normalizedKey);

        try
        {
            var response = await blobClient.DownloadStreamingAsync(cancellationToken: ct);
            return new BlobReadStream(response.Value);
        }
        catch (RequestFailedException ex) when (ex.Status == 404 || string.Equals(ex.ErrorCode, "BlobNotFound", StringComparison.Ordinal))
        {
            throw new FileNotFoundException($"Blob '{normalizedKey}' was not found.", normalizedKey, ex);
        }
    }

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var normalizedKey = ValidateAndNormalizeStorageKey(storageKey);
        var blobClient = _containerClient.GetBlobClient(normalizedKey);
        var response = await blobClient.ExistsAsync(ct);
        return response.Value;
    }

    public async Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var normalizedKey = ValidateAndNormalizeStorageKey(storageKey);
        var blobClient = _containerClient.GetBlobClient(normalizedKey);
        var response = await blobClient.DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: ct);
        return response.Value;
    }

    public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(
        string storageKey,
        Guid attemptKey,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _ = ValidateAndNormalizeStorageKey(storageKey);
        _ = attemptKey;

        // Azure Blob Storage lacks server-side socket/writer termination proof; always fail-closed (DATA-06).
        return Task.FromResult(StorageTerminationResult.Ambiguous);
    }

    private static string ValidateAndNormalizeStorageKey(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException("Storage key must not be null or empty.", nameof(storageKey));
        }

        if (Path.IsPathRooted(storageKey) || storageKey.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("Storage key must be a relative path without root or drive qualifiers.", nameof(storageKey));
        }

        var normalized = storageKey.Replace('\\', '/').Trim();
        if (normalized.StartsWith('/'))
        {
            throw new ArgumentException("Storage key must not start with a leading separator.", nameof(storageKey));
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => string.Equals(s, "..", StringComparison.Ordinal) || string.Equals(s, ".", StringComparison.Ordinal)))
        {
            throw new ArgumentException("Storage key must not contain relative traversal segments.", nameof(storageKey));
        }

        return normalized;
    }

    private sealed class BlobReadStream(BlobDownloadStreamingResult downloadResult) : Stream
    {
        private readonly Stream _inner = downloadResult.Content;

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => _inner.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                downloadResult.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            downloadResult.Dispose();
            await base.DisposeAsync();
        }
    }
}
