using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmAccessReset;

public sealed record ConfirmAccessResetCommand(string Token, string NewPassword) : ICommand
{
    public string Token { get; init; } = Token?.Trim() ?? string.Empty;
}
