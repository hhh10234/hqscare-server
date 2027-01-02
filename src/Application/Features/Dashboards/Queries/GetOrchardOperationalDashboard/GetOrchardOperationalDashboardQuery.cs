using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalDashboard;

public sealed record GetOrchardOperationalDashboardQuery(int BoundedLimit = 5, Guid? OrchardId = null)
    : IQuery<Result<OrchardOperationalDashboardResponse>>;
