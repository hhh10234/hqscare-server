using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;

public sealed record CreateRejoinRequestCommand(
    Guid TaskId,
    string Name,
    string PhoneNumber) : ICommand<Result<WorkerRecoveryReceiptResponse>>;
