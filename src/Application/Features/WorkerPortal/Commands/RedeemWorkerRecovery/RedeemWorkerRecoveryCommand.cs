using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;

public sealed record RedeemWorkerRecoveryCommand(
    Guid TaskId,
    Guid RequestId,
    bool HasNonEmptyBody = false) : ICommand<Result<RedeemWorkerRecoveryResult>>;
