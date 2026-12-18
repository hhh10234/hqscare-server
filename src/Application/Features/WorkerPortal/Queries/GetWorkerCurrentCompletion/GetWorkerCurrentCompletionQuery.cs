using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;

public sealed record GetWorkerCurrentCompletionQuery(Guid TaskId)
    : IQuery<Result<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>>;
