using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.BootstrapWorker;

public sealed record BootstrapWorkerCommand(string? InvitationToken) : ICommand<Result<WorkerBootstrapResponse>>;
