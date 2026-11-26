using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.ConfirmEmailVerification;

public sealed record ConfirmEmailVerificationCommand(string Code, byte[] RowVersion) : ICommand
{
    public string Code { get; init; } = Code?.Trim() ?? string.Empty;
}
