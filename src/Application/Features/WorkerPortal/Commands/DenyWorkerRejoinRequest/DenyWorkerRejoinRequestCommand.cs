using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.DenyWorkerRejoinRequest;

public sealed record DenyWorkerRejoinRequestCommand(
    Guid TaskId,
    Guid RequestId,
    string RequestRowVersion,
    string TaskRowVersion) : ICommand<Result<WorkerRejoinDecisionResponse>>;
