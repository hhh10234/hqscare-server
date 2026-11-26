using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;

public sealed record CreateWorkerProgressUpdateCommand(
    Guid TaskId,
    string? Note,
    string? IssueFlag,
    string? RowVersion) : ICommand<Result<WorkerProgressUpdateResponseDto>>;
