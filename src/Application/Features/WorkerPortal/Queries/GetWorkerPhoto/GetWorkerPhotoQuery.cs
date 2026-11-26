using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;

public sealed record GetWorkerPhotoQuery(
    Guid TaskId,
    Guid PhotoId) : IQuery<Result<WorkerPhotoStreamDto>>;
