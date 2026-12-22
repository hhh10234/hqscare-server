using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;

public sealed record CompleteCareTaskCommand(
    Guid Id,
    IReadOnlyList<Guid> PhotoAttachmentIds,
    string? CompletionNotes,
    string RowVersion
) : ICommand<Result<CareTaskActionResponse>>;
