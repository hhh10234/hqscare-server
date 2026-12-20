using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.JoinWorkerTask;

public sealed record JoinWorkerTaskCommand(
    Guid TaskId,
    string Name,
    string PhoneNumber) : ICommand<Result<JoinWorkerTaskResult>>;
