using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Commands.RefreshToken;

public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<Result<AuthResponseDto>>;
