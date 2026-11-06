using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination.Queries.GetCooperativeCoordinationIndicator;

public sealed record GetCooperativeCoordinationIndicatorQuery(
    string Indicator,
    int PageNumber = 1,
    int PageSize = 20)
    : IQuery<Result<PaginatedList<CooperativeIndicatorItemDto>>>;
