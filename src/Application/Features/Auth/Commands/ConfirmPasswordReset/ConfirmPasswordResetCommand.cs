using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmPasswordReset;

public sealed record ConfirmPasswordResetCommand(
    string Email,
    string Code,
    string NewPassword) : ICommand
{
    public string Email { get; init; } = Email?.Trim() ?? string.Empty;
    public string Code { get; init; } = Code?.Trim() ?? string.Empty;
}
