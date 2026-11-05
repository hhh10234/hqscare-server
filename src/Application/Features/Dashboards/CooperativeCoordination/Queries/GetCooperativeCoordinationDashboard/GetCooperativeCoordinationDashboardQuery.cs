using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination.Queries.GetCooperativeCoordinationDashboard;

public sealed record GetCooperativeCoordinationDashboardQuery(int BoundedLimit = 5)
    : IQuery<Result<CooperativeCoordinationDashboardDto>>;
