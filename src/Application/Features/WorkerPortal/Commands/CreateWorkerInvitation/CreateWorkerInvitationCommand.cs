using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerInvitation;

public sealed record CreateWorkerInvitationCommand(
    Guid TaskId,
    string RowVersion) : ICommand<Result<CreateWorkerInvitationResult>>;
