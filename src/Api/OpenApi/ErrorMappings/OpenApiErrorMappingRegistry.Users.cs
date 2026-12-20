using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterUsers()
    {
        // 1. Users_CreateOrchardOwner
        ForAction<UsersController>(
            nameof(UsersController.CreateOrchardOwnerAsync),
            expectedOperationId: "Users_CreateOrchardOwner",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.UsernameRequired,
                    UserValidationCodes.UsernameTooShort,
                    UserValidationCodes.UsernameTooLong,
                    UserValidationCodes.UsernameInvalidFormat,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.PasswordRequired,
                    UserValidationCodes.PasswordTooShort,
                    UserValidationCodes.PasswordMissingUppercase,
                    UserValidationCodes.PasswordMissingLowercase,
                    UserValidationCodes.PasswordMissingDigit,
                    UserValidationCodes.PasswordMissingSpecialChar);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.UsernameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this username already exists.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this email address already exists.");
            });

        ForAction<UsersController>(
            nameof(UsersController.GetOrchardOwnersPagedAsync),
            expectedOperationId: "Users_GetOrchardOwnersPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        ForAction<UsersController>(
            nameof(UsersController.GetOrchardOwnerByIdAsync),
            expectedOperationId: "Users_GetOrchardOwnerById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserValidationCodes.IdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "User ID route or query parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested user ID does not exist in the database or has been soft-deleted.");
            });

        ForAction<UsersController>(
            nameof(UsersController.ToggleOrchardOwnerStatusAsync),
            expectedOperationId: "Users_ToggleOrchardOwnerStatus",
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
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.IsActiveRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.StatusAlreadySet.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account already has the requested status.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to update active status was not found.");
            });

        ForAction<UsersController>(
            nameof(UsersController.ResetOrchardOwnerAccessAsync),
            expectedOperationId: "Users_ResetOrchardOwnerAccess",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.IdentityVerifiedRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden, UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode, "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The target orchard owner was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The account must be activated before access can be reset.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UserErrors.ContactEmailNotVerified.Code,
                    ErrorPayloadLocation.ErrorCode, "The owner's email is not verified, so no reset link can be sent.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable, UserErrors.AccessResetDeliveryFailed.Code,
                    ErrorPayloadLocation.ErrorCode, "SMTP could not accept the reset email; nothing was changed.");
            });

        ForAction<UsersController>(
            nameof(UsersController.UnlockOrchardOwnerAsync),
            expectedOperationId: "Users_UnlockOrchardOwner",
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
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to unlock was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.AccountNotLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account is not currently locked.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account must be activated before it can be unlocked.");
            });

        ForAction<UsersController>(
            nameof(UsersController.RequestOrchardOwnerEmailChangeAsync),
            expectedOperationId: "Users_RequestOrchardOwnerEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired, UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.ReasonRequired, UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status403Forbidden, UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode, "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The target orchard owner was not found.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The orchard owner account is inactive.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailUnchanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email is already the owner's email.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email belongs to another account.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailChangeCooldown.Code,
                    ErrorPayloadLocation.ErrorCode, "A code was sent for this owner within the cooldown period.");
            });

        ForAction<UsersController>(
            nameof(UsersController.UpdateOrchardOwnerAsync),
            expectedOperationId: "Users_UpdateOrchardOwner",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to update was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
            });
    }
}
