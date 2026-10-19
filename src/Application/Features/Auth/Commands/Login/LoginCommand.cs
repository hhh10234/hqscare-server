using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed record LoginCommand(
    string Email,
    string Password) : ICommand<Result<AuthResponseDto>>;
