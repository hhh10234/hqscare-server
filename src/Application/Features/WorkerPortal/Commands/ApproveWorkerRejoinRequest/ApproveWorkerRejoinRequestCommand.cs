using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ApproveWorkerRejoinRequest;

public sealed record ApproveWorkerRejoinRequestCommand(
    Guid TaskId,
    Guid RequestId,
    string RequestRowVersion,
    string TaskRowVersion,
    Guid SelectedWorkerId) : ICommand<Result<WorkerRejoinDecisionResponse>>;
