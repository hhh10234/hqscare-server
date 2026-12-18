using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;

public sealed record UpdatePlantInformationCommand(
    Guid Id,
    Guid? VarietyId,
    DateOnly? PlantingDate,
    string? Notes,
    string? RowVersion) : ICommand<Result<PlantInformationResponse>>;
