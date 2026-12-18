using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;

public sealed record GetWorkerTargetPlantsQuery(
    Guid TaskId,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<WorkerTargetPlantItemResponse>>>, IWindowedPaginatedQuery;
