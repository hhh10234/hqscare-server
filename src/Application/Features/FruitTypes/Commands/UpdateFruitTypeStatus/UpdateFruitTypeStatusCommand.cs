using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;

public sealed record UpdateFruitTypeStatusCommand(Guid Id, bool? IsActive, byte[] RowVersion) : ICommand;
