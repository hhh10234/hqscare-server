using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.RequestRecoveryEmailChange;

public sealed record RequestRecoveryEmailChangeCommand(string Email, byte[] RowVersion) : ICommand
{
    public string Email { get; init; } = Email?.Trim().ToLowerInvariant() ?? string.Empty;
}
