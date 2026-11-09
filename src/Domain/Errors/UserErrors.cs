using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class UserErrors
{
    [ErrorMetadata(
        Description = "The recovery email change code is invalid or expired.",
        Conditions = "The challenge is missing, expired, exhausted, already consumed, or does not match the current account version and new email.",
        Distinctions = "Authenticated email-change verification, not a password reset code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.Both)]
    public static readonly Error InvalidEmailChangeCode =
        Error.Validation("User.InvalidEmailChangeCode", "The recovery email change code is invalid or expired.");

    [ErrorMetadata(
        Description = "Please wait before requesting another recovery email change code.",
        Conditions = "The account has requested a code within the cooldown period or a newer challenge replaced the pending send.",
        Distinctions = "Account-level email-change cooldown, not an IP rate limit.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EmailChangeCooldown =
        Error.Conflict("User.EmailChangeCooldown", "Please wait before requesting another recovery email change code.");

    public const string NotFoundCode = "User.NotFound";
    public const string AccountLockedTemporarilyCode = "User.AccountLockedTemporarily";

    [ErrorMetadata(NotFoundCode,
        Description = "User with the specified identifier was not found.",
        Conditions = "The requested user ID does not exist in the database or has been soft-deleted.",
        Distinctions = "Distinct from Auth.Unauthorized (caller unauthenticated) and Auth.Forbidden (caller lacks permissions).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"User with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "A user with this email address already exists.",
        Conditions = "Registration attempt with an email that is already registered in the system.",
        Distinctions = "Distinct from Common.UniqueConstraintViolation (business email validation check vs database unique constraint).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EmailAlreadyExists =
        Error.Conflict("User.EmailAlreadyExists", "A user with this email address already exists.");

    [ErrorMetadata(
        Description = "A user with this username already exists.",
        Conditions = "Account creation attempt with a username that is already registered in the system.",
        Distinctions = "Distinct from User.EmailAlreadyExists and Common.UniqueConstraintViolation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UsernameAlreadyExists =
        Error.Conflict("User.UsernameAlreadyExists", "A user with this username already exists.");

    [ErrorMetadata(
        Description = "Invalid username or password.",
        Conditions = "Authentication failed due to incorrect username or password combination.",
        Distinctions = "Distinct from User.AccountLocked and User.AccountLockedTemporarily (credentials invalid vs account restricted). Does not disclose which part was incorrect.",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("User.InvalidCredentials", "Invalid username or password.");

    [ErrorMetadata(
        Description = "This account has been deactivated or locked by an administrator.",
        Conditions = "User account has isActive = false set administratively.",
        Distinctions = "Distinct from User.AccountLockedTemporarily (administrative deactivation that can be reactivated by Admin vs temporary rate-based lockout).",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AccountLocked =
        Error.Forbidden("User.AccountLocked", "This account has been deactivated or locked by an administrator.");

    [ErrorMetadata(AccountLockedTemporarilyCode,
        Description = "Account is temporarily locked due to too many failed login attempts.",
        Conditions = "Consecutive failed login attempts reached or exceeded the configured lockout threshold.",
        Distinctions = "Distinct from User.AccountLocked (temporary rate lockout with dynamic duration in response title vs administrative deactivation).",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error AccountLockedTemporarily(int minutes) =>
        Error.Forbidden(AccountLockedTemporarilyCode, $"Account is temporarily locked due to too many failed login attempts. Please try again after {minutes} minutes.");

    [ErrorMetadata(
        Description = "Administrators cannot delete their own account.",
        Conditions = "Admin user attempted to delete their own account.",
        Distinctions = "Form-level validation error returned in both errorCode and validationErrors[].code with field empty string.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.Both)]
    public static readonly Error CannotDeleteSelf =
        Error.Validation("User.CannotDeleteSelf", "Administrators cannot delete their own account.");

    [ErrorMetadata(
        Description = "Administrators cannot deactivate their own account.",
        Conditions = "Admin user attempted to deactivate their own account.",
        Distinctions = "Form-level validation error returned in both errorCode and validationErrors[].code with field empty string.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.Both)]
    public static readonly Error CannotDeactivateSelf =
        Error.Validation("User.CannotDeactivateSelf", "Administrators cannot deactivate their own account.");

    [ErrorMetadata(
        Description = "The current password provided is incorrect.",
        Conditions = "Password change request where the provided current password does not match the stored hash.",
        Distinctions = "Form-level validation error returned in both errorCode and validationErrors[].code with field empty string.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.Both)]
    public static readonly Error InvalidCurrentPassword =
        Error.Validation("User.InvalidCurrentPassword", "The current password provided is incorrect.");

    [ErrorMetadata(
        Description = "A user with this phone number already exists.",
        Conditions = "Account creation or update attempt with a phone number that is already registered to another active user.",
        Distinctions = "Distinct from User.EmailAlreadyExists and Common.UniqueConstraintViolation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PhoneNumberAlreadyExists =
        Error.Conflict("User.PhoneNumberAlreadyExists", "A user with this phone number already exists.");

    [ErrorMetadata(
        Description = "The account is not currently locked.",
        Conditions = "Administrative unlock attempt on an account that is not locked out.",
        Distinctions = "State conflict error.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AccountNotLocked =
        Error.Conflict("User.AccountNotLocked", "The account is not currently locked.");

    [ErrorMetadata(
        Description = "The account must be activated before it can be unlocked.",
        Conditions = "Administrative unlock attempt on an inactive orchard owner account.",
        Distinctions = "Distinct from User.AccountNotLocked, which applies to active accounts without a temporary lockout.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AccountInactive =
        Error.Conflict("User.AccountInactive", "The account must be activated before it can be unlocked.");

    [ErrorMetadata(
        Description = "The account already has the requested status.",
        Conditions = "Attempting to activate an already active account or deactivate an already inactive account.",
        Distinctions = "Idempotent/state conflict error.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusAlreadySet =
        Error.Conflict("User.StatusAlreadySet", "The account already has the requested status.");

    [ErrorMetadata(
        Description = "Only orchard owner accounts can be managed via this endpoint.",
        Conditions = "Attempting to perform orchard owner operations on a non-owner user.",
        Distinctions = "Role boundary enforcement error.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotModifyNonOrchardOwner =
        Error.Forbidden("User.CannotModifyNonOrchardOwner", "Only orchard owner accounts can be managed via this endpoint.");
}
