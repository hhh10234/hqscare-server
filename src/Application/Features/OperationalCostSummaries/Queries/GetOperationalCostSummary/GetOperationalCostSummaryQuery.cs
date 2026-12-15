using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;

public sealed record GetOperationalCostSummaryQuery(
    Guid OrchardId,
    CostSummaryScope? Scope,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Guid? TargetId = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<OperationalCostSummaryResponse>>, IPaginatedQuery;
