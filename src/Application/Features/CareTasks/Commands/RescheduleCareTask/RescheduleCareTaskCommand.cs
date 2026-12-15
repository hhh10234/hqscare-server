using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;

public sealed record RescheduleCareTaskCommand(
    Guid Id,
    DateOnly NewExecutionDate,
    string? Reason,
    string RowVersion
) : ICommand<Result<RescheduleCareTaskResponse>>;
