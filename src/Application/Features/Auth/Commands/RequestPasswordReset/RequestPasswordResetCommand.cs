using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Auth.Commands.RequestPasswordReset;

public sealed record RequestPasswordResetCommand(string Email) : ICommand
{
    public string Email { get; init; } = Email?.Trim() ?? string.Empty;
}
