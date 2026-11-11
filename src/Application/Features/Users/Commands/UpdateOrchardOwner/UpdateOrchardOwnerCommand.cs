using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;

public sealed record UpdateOrchardOwnerCommand(
    Guid TargetUserId,
    string FullName,
    string PhoneNumber,
    string Email,
    byte[] RowVersion) : ICommand
{
    public string FullName { get; init; } = FullName?.Trim() ?? string.Empty;
    public string PhoneNumber { get; init; } = PhoneNumber?.Trim() ?? string.Empty;
    public string Email { get; init; } = Email?.Trim().ToLowerInvariant() ?? string.Empty;
}
