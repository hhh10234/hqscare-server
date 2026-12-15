using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.StartCareTask;

public sealed record StartCareTaskCommand(
    Guid Id,
    string RowVersion
) : ICommand<Result<CareTaskActionResponse>>;
