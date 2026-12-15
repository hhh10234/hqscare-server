using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.DownloadCoordinationDocument;

internal sealed class DownloadCoordinationDocumentQueryHandler(ICoordinationDocuments documents)
    : IRequestHandler<DownloadCoordinationDocumentQuery, Result<CoordinationDocumentDownloadResponse>>
{
    public async Task<Result<CoordinationDocumentDownloadResponse>> Handle(DownloadCoordinationDocumentQuery request, CancellationToken ct) =>
        await documents.DownloadAsync(request.TargetType, request.TargetId, request.Id, ct);
}
