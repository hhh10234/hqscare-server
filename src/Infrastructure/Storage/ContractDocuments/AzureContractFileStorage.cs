using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using HQSCare.Application.Features.OutputContracts;

namespace HQSCare.Infrastructure.Storage;

internal sealed class AzureContractFileStorage(BlobContainerClient container, string ownedPrefix) : IContractFileStorage, IContractFileMetadataReader, IContractFileInventory
{
    private BlobClient Blob(string objectKey)
    {
        if (string.IsNullOrWhiteSpace(ownedPrefix) || !objectKey.StartsWith(ownedPrefix, StringComparison.Ordinal) ||
            objectKey.Length <= ownedPrefix.Length || objectKey.Contains("..", StringComparison.Ordinal) || objectKey.Contains('\\'))
        {
            throw new ArgumentException("The object key is outside the adapter-owned prefix.", nameof(objectKey));
        }
        return container.GetBlobClient(objectKey);
    }

    public async Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
    {
        var result = await Blob(objectKey).UploadAsync(content, new BlobUploadOptions
        {
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        }, ct);
        var properties = await Blob(objectKey).GetPropertiesAsync(cancellationToken: ct);
        return new StoredContractFile(objectKey, result.Value.ETag.ToString(), properties.Value.ContentLength);
    }

    public async Task<ContractFileMetadata?> GetMetadataAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            var properties = await Blob(objectKey).GetPropertiesAsync(cancellationToken: ct);
            return new ContractFileMetadata(objectKey, properties.Value.ETag.ToString(),
                properties.Value.ContentLength, properties.Value.ContentType);
        }
        catch (RequestFailedException exception) when (exception.Status == 404 && exception.ErrorCode == BlobErrorCode.BlobNotFound.ToString())
        {
            return null;
        }
    }

    public async Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            var response = await Blob(objectKey).DownloadStreamingAsync(cancellationToken: ct);
            return new ContractFileRead(response.Value.Content, response.Value.Details.ContentLength, response.Value.Details.ContentType);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    public async Task<ContractFileInventoryPage> ReadOwnedPageAsync(string? continuationToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ownedPrefix)) { throw new InvalidOperationException("An owned inventory prefix is required."); }
        await foreach (var page in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, ownedPrefix, ct).AsPages(continuationToken, 100))
        {
            return new ContractFileInventoryPage(page.Values.Select(b => b.Name).ToArray(), page.ContinuationToken);
        }
        return new ContractFileInventoryPage([], null);
    }

    public async Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct)
    {
        await Blob(objectKey).DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots,
            new BlobRequestConditions { IfMatch = new ETag(expectedETag) }, ct);
    }
}
