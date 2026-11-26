using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;

public sealed record GetWorkerTaskDetailQuery(Guid TaskId) : IQuery<Result<WorkerTaskDetailDto>>;
