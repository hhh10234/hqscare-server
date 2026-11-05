using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.OrchardOperational.Queries.GetOrchardOperationalDashboard;

public sealed record GetOrchardOperationalDashboardQuery(int BoundedLimit = 5)
    : IQuery<Result<OrchardOperationalDashboardDto>>;
