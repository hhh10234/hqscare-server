using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Units.Commands.CreateUnit;

public sealed record CreateUnitByNameCommand(string Name, string? Description)
    : ICommand<Result<CreateUnitResponseDto>>;
