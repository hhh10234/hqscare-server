using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.ConfirmRecoveryEmailChange;

public sealed record ConfirmRecoveryEmailChangeCommand(string Email, string Code, byte[] RowVersion) : ICommand
{
    public string Email { get; init; } = Email?.Trim().ToLowerInvariant() ?? string.Empty;
    public string Code { get; init; } = Code?.Trim() ?? string.Empty;
}
