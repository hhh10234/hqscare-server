using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;

public sealed record CreateOrchardOwnerCommand(
    string Username,
    string Email,
    string FullName,
    string PhoneNumber,
    string InitialPassword,
    Guid OrchardId) : ICommand<Result<CreateOrchardOwnerResponseDto>>
{
    public string Username { get; init; } = string.IsNullOrWhiteSpace(Username) ? string.Empty : User.NormalizeUsername(Username);
    public string Email { get; init; } = string.IsNullOrWhiteSpace(Email) ? string.Empty : User.NormalizeEmail(Email);
    public string FullName { get; init; } = FullName?.Trim() ?? string.Empty;
    public string PhoneNumber { get; init; } = PhoneNumber?.Trim() ?? string.Empty;
    public string InitialPassword { get; init; } = InitialPassword ?? string.Empty;
}
