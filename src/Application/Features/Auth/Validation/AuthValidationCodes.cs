using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Auth.Validation;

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

    [ValidationCodeMetadata(
        Description = "Access reset token is required.",
        Conditions = "Body parameter token is missing, null, or empty.",
        Distinctions = "Field-level validation error for confirming an access reset link.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AccessResetTokenRequired = "Auth.AccessResetToken.Required";

    [ValidationCodeMetadata(
        Description = "Access reset token format is invalid.",
        Conditions = "Token is not an account id and a 43-character base64url secret separated by a dot.",
        Distinctions = "Format check only; a well-formed but unusable link returns User.InvalidAccessResetToken.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AccessResetTokenInvalidFormat = "Auth.AccessResetToken.InvalidFormat";
}
