using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;

public sealed record UpdateFruitTypeCommand(
    Guid Id, string Name, string? Description, byte[] RowVersion) : ICommand;
