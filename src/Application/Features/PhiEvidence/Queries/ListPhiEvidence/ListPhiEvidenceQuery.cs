using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.PhiEvidence.Queries.ListPhiEvidence;

public sealed record ListPhiEvidenceQuery(Guid CropSeasonId, int PageNumber, int PageSize)
    : IQuery<Result<PaginatedList<PhiEvidenceItemResponse>>>, IPaginatedQuery;
