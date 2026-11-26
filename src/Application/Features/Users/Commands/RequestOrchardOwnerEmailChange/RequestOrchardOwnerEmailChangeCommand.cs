using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.RequestOrchardOwnerEmailChange;

public sealed record RequestOrchardOwnerEmailChangeCommand(
    Guid TargetUserId,
    string Email,
    string? Reason,
    byte[] RowVersion) : ICommand
{
    public string Email { get; init; } = Email?.Trim().ToLowerInvariant() ?? string.Empty;
    public string? Reason { get; init; } = Reason?.Trim();
}
