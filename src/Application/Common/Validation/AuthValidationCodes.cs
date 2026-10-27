using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class AuthValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Refresh token is required.",
        Conditions = "Body parameter refreshToken is null, empty, or whitespace.",
        Distinctions = "Applied to refresh token and logout requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RefreshTokenRequired = "Auth.RefreshToken.Required";

    [ValidationCodeMetadata(
        Description = "Password reset code is required.",
        Conditions = "Password reset code parameter is missing, null, or empty string.",
        Distinctions = "Field-level validation error for confirm password reset request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordResetCodeRequired = "Auth.PasswordResetCode.Required";

    [ValidationCodeMetadata(
        Description = "Password reset code format is invalid.",
        Conditions = "Password reset code does not match exactly 6 numeric digits.",
        Distinctions = "Field-level validation error for confirm password reset request format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordResetCodeInvalidFormat = "Auth.PasswordResetCode.InvalidFormat";
}
