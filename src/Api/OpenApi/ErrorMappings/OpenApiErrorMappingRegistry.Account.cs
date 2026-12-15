using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterAccount()
    {
        // 5. Account_GetMyProfile
        ForAction<AccountController>(
            nameof(AccountController.GetMyProfileAsync),
            expectedOperationId: "Account_GetMyProfile",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user profile corresponding to the authenticated user ID was not found.");
            });

        // 6. Account_UpdateProfile
        ForAction<AccountController>(
            nameof(AccountController.UpdateProfileAsync),
            expectedOperationId: "Account_UpdateProfile",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user profile to update was not found in the database.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
            });

        ForAction<AccountController>(
            nameof(AccountController.RequestRecoveryEmailChangeAsync),
            expectedOperationId: "Account_RequestRecoveryEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    UserErrors.EmailAlreadyExists.Code, UserErrors.EmailChangeCooldown.Code);
            });

        ForAction<AccountController>(
            nameof(AccountController.ConfirmRecoveryEmailChangeAsync),
            expectedOperationId: "Account_ConfirmRecoveryEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.RowVersionRequired,
                    UserValidationCodes.CodeRequired, UserValidationCodes.CodeInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.InvalidEmailChangeCode.Code,
                    ErrorPayloadLocation.Both, "The code does not match an active challenge bound to this account, email and version.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email belongs to another account.");
            });

        ForAction<AccountController>(
            nameof(AccountController.RequestEmailVerificationAsync),
            expectedOperationId: "Account_RequestEmailVerification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    UserErrors.EmailAlreadyVerified.Code, UserErrors.EmailVerificationCooldown.Code);
            });

        ForAction<AccountController>(
            nameof(AccountController.ConfirmEmailVerificationAsync),
            expectedOperationId: "Account_ConfirmEmailVerification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.RowVersionRequired, UserValidationCodes.CodeRequired, UserValidationCodes.CodeInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.InvalidEmailVerificationCode.Code,
                    ErrorPayloadLocation.Both, "The code does not match an active challenge bound to this account, its current email and version.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyVerified.Code,
                    ErrorPayloadLocation.ErrorCode, "The current email is already verified.");
            });

        // 7. Account_ChangePassword
        ForAction<AccountController>(
            nameof(AccountController.ChangePasswordAsync),
            expectedOperationId: "Account_ChangePassword",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.CurrentPasswordRequired,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar,
                    UserValidationCodes.NewPasswordSameAsCurrent);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.InvalidCurrentPassword.Code,
                    ErrorPayloadLocation.Both,
                    "Password change request where the provided current password does not match the stored hash.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user record for password change was not found in the database.");
            });
    }
}
