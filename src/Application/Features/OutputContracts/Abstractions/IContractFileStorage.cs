namespace HQSCare.Application.Features.OutputContracts;

public sealed record StoredContractFile(string ObjectKey, string ETag, long Length);
public sealed record ContractFileRead(Stream Content, long Length, string ContentType) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public interface IContractFileStorage
{
    Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct);
    Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct);
    Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct);
}
