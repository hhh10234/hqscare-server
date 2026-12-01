using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.RequestCareTaskRework;

public sealed record RequestCareTaskReworkCommand(
    Guid Id,
    string ReworkReason,
    string RowVersion
) : ICommand<Result<CareTaskActionResponseDto>>;
