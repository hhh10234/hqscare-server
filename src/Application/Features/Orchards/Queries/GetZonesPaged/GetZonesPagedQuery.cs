using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;

public sealed record GetZonesPagedQuery(
    Guid OrchardId,
    int PageNumber = 1,
    int PageSize = 10) : IQuery<Result<PaginatedList<ZoneResponse>>>, IPaginatedQuery;
