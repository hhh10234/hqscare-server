using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;

public sealed record GetOrchardLayoutVersionsQuery(
    Guid OrchardId,
    int PageNumber,
    int PageSize,
    Guid? CropSeasonId,
    string? SourceType) : IQuery<Result<PaginatedList<OrchardLayoutVersionSummaryResponse>>>, IPaginatedQuery;
