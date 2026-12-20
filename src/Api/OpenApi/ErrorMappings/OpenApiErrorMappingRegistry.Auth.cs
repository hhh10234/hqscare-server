using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterAuth()
    {
        // 2. Auth_Login
        ForAction<AuthController>(
            nameof(AuthController.LoginAsync),
            expectedOperationId: "Auth_Login",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdentifierRequired,
                    UserValidationCodes.IdentifierTooShort,
                    UserValidationCodes.IdentifierTooLong,
                    UserValidationCodes.IdentifierInvalidFormat,
                    UserValidationCodes.PasswordRequired);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    UserErrors.InvalidCredentials.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Authentication failed due to incorrect username or password combination.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLockedTemporarilyCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Consecutive failed login attempts reached or exceeded the configured lockout threshold.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "User account has isActive = false set administratively.");
            });

        // 3. Auth_RefreshToken
        ForAction<AuthController>(
            nameof(AuthController.RefreshTokenAsync),
            expectedOperationId: "Auth_RefreshToken",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    AuthValidationCodes.RefreshTokenRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Body parameter refreshToken is null, empty, or whitespace.");
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.InvalidRefreshToken.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Refresh token is not found, expired, or invalidated by user-wide revocation or session logout (distinct from token reuse).");
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.RefreshTokenReused.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A revoked or previously used refresh token was presented, indicating potential token theft.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "User account has isActive = false set administratively.");
            });

        // 4. Auth_Logout
        ForAction<AuthController>(
            nameof(AuthController.LogoutAsync),
            expectedOperationId: "Auth_Logout",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    AuthValidationCodes.RefreshTokenRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Body parameter refreshToken is null, empty, or whitespace.");
            });

        // 4b. Auth_RequestPasswordReset
        ForAction<AuthController>(
            nameof(AuthController.RequestPasswordResetAsync),
            expectedOperationId: "Auth_RequestPasswordReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong);
            });

        // 4c. Auth_ConfirmPasswordReset
        ForAction<AuthController>(
            nameof(AuthController.ConfirmAccessResetAsync),
            expectedOperationId: "Auth_ConfirmAccessReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    AuthValidationCodes.AccessResetTokenRequired,
                    AuthValidationCodes.AccessResetTokenInvalidFormat,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar,
                    UserValidationCodes.NewPasswordSameAsCurrent);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.InvalidAccessResetToken.Code,
                    ErrorPayloadLocation.Both,
                    "The link is unknown, expired, already used, replaced, no longer matches the password, or the account is inactive.");
            });

        ForAction<AuthController>(
            nameof(AuthController.ConfirmPasswordResetAsync),
            expectedOperationId: "Auth_ConfirmPasswordReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong,
                    AuthValidationCodes.PasswordResetCodeRequired,
                    AuthValidationCodes.PasswordResetCodeInvalidFormat,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.InvalidPasswordResetCode.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The password reset code is invalid, expired, or has exceeded the maximum number of attempts.");
            });
    }
}
