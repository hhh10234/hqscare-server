namespace HQSCare.Application.Features.Auth.Contracts;

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    string Role,
    bool MustChangePassword);
