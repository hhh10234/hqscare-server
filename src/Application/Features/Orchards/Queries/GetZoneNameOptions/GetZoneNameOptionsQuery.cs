using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetZoneNameOptions;

public sealed record GetZoneNameOptionsQuery(Guid OrchardId, string? SearchTerm, int PageNumber, int PageSize)
    : IQuery<Result<PaginatedList<ZoneNameOptionResponse>>>, IPaginatedQuery;
