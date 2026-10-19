using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class AuthErrors
{
    [ErrorMetadata(
        Description = "The refresh token is invalid, expired, or belongs to a revoked user/session.",
        Conditions = "Refresh token is not found, expired, or invalidated by user-wide revocation or session logout. Distinct from token reuse.",
        Distinctions = "Distinct from Auth.RefreshTokenReused (token was already rotated/revoked in currentToken.IsRevoked) and Auth.Unauthorized (access token issue).",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("Auth.InvalidRefreshToken", "The refresh token is invalid or has expired.");

    [ErrorMetadata(
        Description = "The refresh token has already been used and revoked. All active sessions have been terminated.",
        Conditions = "A revoked or previously used refresh token was presented, indicating potential token theft.",
        Distinctions = "Distinct from Auth.InvalidRefreshToken (generic invalid/expired token). Triggers automatic revocation of all user sessions.",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RefreshTokenReused =
        Error.Unauthorized("Auth.RefreshTokenReused", "The refresh token has already been used and revoked. All active sessions have been terminated.");
}
