using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.RevokeWorkerInvitation;

public sealed record RevokeWorkerInvitationCommand(
    Guid TaskId,
    string RowVersion) : ICommand<Result<RevokeWorkerInvitationResponse>>;
