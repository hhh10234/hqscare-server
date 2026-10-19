using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.UpdateUserStatus;

public sealed record UpdateUserStatusCommand(Guid Id, bool? IsActive) : ICommand;
