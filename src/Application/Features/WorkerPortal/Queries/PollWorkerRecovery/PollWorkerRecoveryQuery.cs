using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.PollWorkerRecovery;

public sealed record PollWorkerRecoveryQuery(
    Guid TaskId,
    Guid RequestId) : IQuery<Result<WorkerRejoinStatusResponse>>;
