using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;

public sealed record GetCoordinationDocumentsQuery(string TargetType, Guid TargetId, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<CoordinationDocumentResponse>>>, IPaginatedQuery;
