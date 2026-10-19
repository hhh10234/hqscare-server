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
}
