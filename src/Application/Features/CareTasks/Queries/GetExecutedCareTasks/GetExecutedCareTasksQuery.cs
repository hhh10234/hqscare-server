using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;

public sealed record GetExecutedCareTasksQuery(
    Guid OrchardId,
    CareTaskStatus? Status = null,
    bool? LaborCostRecorded = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<ExecutedCareTaskResponse>>>, IPaginatedQuery;
