using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;

public sealed record GetCareScheduleQuery(
    Guid? OrchardId = null,
    Guid? CropSeasonId = null,
    Guid? ZoneId = null,
    Guid? StageId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    string? CareType = null,
    string? Status = null,
    string? OperationalState = null,
    int PageNumber = 1,
    int PageSize = 20)
    : IRequest<Result<CareScheduleResponse>>, IPaginatedQuery;
