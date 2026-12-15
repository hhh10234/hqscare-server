using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed record LoginCommand(
    string Identifier,
    string Password) : ICommand<Result<AuthResponse>>
{
    public string Identifier { get; init; } = Identifier?.Trim() ?? string.Empty;
}
