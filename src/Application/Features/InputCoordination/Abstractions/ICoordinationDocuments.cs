using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Models;

namespace HQSCare.Application.Features.InputCoordination;

public interface ICoordinationDocuments
{
    Task<Result<CoordinationDocumentResponse>> UploadAsync(string targetType, Guid targetId, string fileName, byte[] content, CancellationToken ct);
    Task<Result<CoordinationDocumentDownloadResponse>> DownloadAsync(string targetType, Guid targetId, Guid id, CancellationToken ct);
    Task<Result<PaginatedList<CoordinationDocumentResponse>>> ListAsync(string targetType, Guid targetId, int pageNumber, int pageSize, CancellationToken ct);
    void CompleteUpload(bool committed);
}
