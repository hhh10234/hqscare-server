using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionPhotos;

public sealed record GetWorkerHistoryCompletionPhotosQuery(
    Guid TaskId,
    long HistoryOrdinal,
    string? HistoryRowVersion,
    long PageNumber = 1,
    int PageSize = 20) : IQuery<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>>, IWorkerPortalPaginatedQuery;
