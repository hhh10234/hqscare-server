using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;

public sealed record GetWorkerCurrentCompletionQuery(Guid TaskId)
    : IQuery<Result<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>>;
