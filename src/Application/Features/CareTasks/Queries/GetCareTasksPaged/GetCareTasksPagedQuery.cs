using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;

public sealed record GetCareTasksPagedQuery(
    Guid MemberOrchardId,
    int PageNumber = 1,
    int PageSize = 10,
    CareTaskStatus? Status = null,
    CareTaskType? TaskType = null,
    Guid? ZoneId = null,
    Guid? CropSeasonId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    bool IsOverdueOnly = false)
    : IRequest<Result<PaginatedList<CareTaskSummaryResponse>>>, IPaginatedQuery;
