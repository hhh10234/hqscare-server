using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.OrchardOperational.Queries.GetOrchardOperationalIndicator;

public sealed record GetOrchardOperationalIndicatorQuery(
    string Indicator,
    int PageNumber = 1,
    int PageSize = 20)
    : IQuery<Result<PaginatedList<OrchardIndicatorItemDto>>>;
