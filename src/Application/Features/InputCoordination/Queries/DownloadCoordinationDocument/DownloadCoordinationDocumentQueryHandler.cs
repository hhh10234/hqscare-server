using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.DownloadCoordinationDocument;

internal sealed class DownloadCoordinationDocumentQueryHandler(ICoordinationDocuments documents)
    : IRequestHandler<DownloadCoordinationDocumentQuery, Result<CoordinationDocumentDownloadDto>>
{
    public async Task<Result<CoordinationDocumentDownloadDto>> Handle(DownloadCoordinationDocumentQuery request, CancellationToken ct) =>
        await documents.DownloadAsync(request.TargetType, request.TargetId, request.Id, ct);
}
