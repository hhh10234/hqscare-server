using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed record LoginCommand(
    string Identifier,
    string Password) : ICommand<Result<AuthResponseDto>>
{
    public string Identifier { get; init; } = Identifier?.Trim() ?? string.Empty;
}
