using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;

public sealed record CompleteWorkerTaskCommand(
    Guid TaskId,
    IReadOnlyList<Guid>? PhotoAttachmentIds,
    string? CompletionNotes,
    string? RowVersion) : ICommand<Result<WorkerCompleteTaskResponse>>;
