using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.DeleteUser;

public sealed record DeleteUserCommand(Guid Id) : ICommand;
