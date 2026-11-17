using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;

public sealed record UpdateInputProductStatusCommand(Guid Id, bool? IsActive, byte[] RowVersion) : ICommand;
