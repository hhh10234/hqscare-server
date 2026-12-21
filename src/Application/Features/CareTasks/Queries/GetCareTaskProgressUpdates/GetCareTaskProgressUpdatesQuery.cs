using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskProgressUpdates;

public sealed record GetCareTaskProgressUpdatesQuery(Guid Id, int PageNumber = 1, int PageSize = 12)
    : IRequest<Result<PaginatedList<CareTaskProgressUpdateResponse>>>, IPaginatedQuery;
