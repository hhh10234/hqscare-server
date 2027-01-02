using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;

public sealed record GetOrchardOperationalIndicatorQuery(
    string Indicator,
    int PageNumber = 1,
    int PageSize = 20,
    Guid? OrchardId = null)
    : IQuery<Result<PaginatedList<OrchardIndicatorItemResponse>>>, IPaginatedQuery;
