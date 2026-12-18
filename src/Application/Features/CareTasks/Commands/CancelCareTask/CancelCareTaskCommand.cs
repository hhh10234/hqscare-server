using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;

public sealed record CancelCareTaskCommand(
    Guid Id,
    string CancellationReason,
    string RowVersion
) : ICommand<Result<CancelCareTaskResponse>>;
