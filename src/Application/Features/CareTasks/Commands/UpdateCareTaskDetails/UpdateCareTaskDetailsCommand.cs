using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;

public sealed record UpdateCareTaskDetailsCommand(
    Guid Id,
    string? WorkInstructions,
    string? Notes,
    CareTaskExecutionMethod ExecutionMethod,
    IReadOnlyList<PlannedResourceInputDto>? PlannedResources,
    string RowVersion
) : ICommand<Result<UpdateCareTaskDetailsResponseDto>>;
