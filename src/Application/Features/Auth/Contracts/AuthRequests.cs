namespace HQSCare.Application.Features.Auth.Contracts;

public sealed record LoginRequest(
    string Identifier,
    string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record RequestPasswordResetRequest(string Email);

public sealed record ConfirmAccessResetRequest(string Token, string NewPassword);

public sealed record ConfirmPasswordResetRequest(
    string Email,
    string Code,
    string NewPassword);
