using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Auth.Commands.Logout;

public sealed record LogoutCommand(string RefreshToken) : ICommand;
