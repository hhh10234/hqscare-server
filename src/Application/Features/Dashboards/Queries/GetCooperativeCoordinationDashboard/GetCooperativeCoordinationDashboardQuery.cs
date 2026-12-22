using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationDashboard;

public sealed record GetCooperativeCoordinationDashboardQuery(int BoundedLimit = 5)
    : IQuery<Result<CooperativeCoordinationDashboardResponse>>;
