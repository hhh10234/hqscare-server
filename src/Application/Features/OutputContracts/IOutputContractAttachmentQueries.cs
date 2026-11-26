using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;

namespace HQSCare.Application.Features.OutputContracts;

public interface IOutputContractAttachmentQueries
{
    Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct);
    Task<PaginatedList<AttachmentMetadataDto>> GetPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct);
    Task<ContractAttachmentFile?> FindFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct);
}

public sealed record ContractAttachmentFile(string ObjectKey, string FileName);

public sealed class AttachmentContent(Stream content, long length, string fileName) : IAsyncDisposable
{
    public Stream Content { get; } = content;
    public long Length { get; } = length;
    public string FileName { get; } = fileName;

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
