using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed record LoginCommand(
    string Username,
    string Password) : ICommand<Result<AuthResponseDto>>
{
    public string Username { get; init; } = Username?.Trim() ?? string.Empty;
}
