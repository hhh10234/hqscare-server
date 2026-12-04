using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;

internal sealed class GetCoordinationDocumentsQueryHandler(ICoordinationDocuments documents)
    : IRequestHandler<GetCoordinationDocumentsQuery, Result<PaginatedList<CoordinationDocumentDto>>>
{
    public async Task<Result<PaginatedList<CoordinationDocumentDto>>> Handle(GetCoordinationDocumentsQuery request, CancellationToken ct) =>
        await documents.ListAsync(request.TargetType, request.TargetId, request.PageNumber, request.PageSize, ct);
}
