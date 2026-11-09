using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class UserValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Verification code is required.",
        Conditions = "Email-change verification code is missing or empty.",
        Distinctions = "Required code for authenticated recovery email changes.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CodeRequired = "User.Code.Required";

    [ValidationCodeMetadata(
        Description = "Verification code must contain six digits.",
        Conditions = "Email-change verification code is not six ASCII digits.",
        Distinctions = "Format validation only; invalid or expired challenges use User.InvalidEmailChangeCode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CodeInvalidFormat = "User.Code.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Username is required.",
        Conditions = "Username field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for user username.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UsernameRequired = "User.Username.Required";

    [ValidationCodeMetadata(
        Description = "Username must be at least 3 characters long.",
        Conditions = "Username string length is less than 3 characters.",
        Distinctions = "Field-level validation error for minimum username length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UsernameTooShort = "User.Username.TooShort";

    [ValidationCodeMetadata(
        Description = "Username must not exceed 50 characters.",
        Conditions = "Username string length is greater than 50 characters.",
        Distinctions = "Field-level validation error for maximum username length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UsernameTooLong = "User.Username.TooLong";

    [ValidationCodeMetadata(
        Description = "Username format is invalid.",
        Conditions = "Username contains characters outside the allowed set (letters, digits, underscores, periods, hyphens).",
        Distinctions = "Field-level validation error for username regex format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UsernameInvalidFormat = "User.Username.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Identifier is required.",
        Conditions = "Identifier field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for user login identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdentifierRequired = "User.Identifier.Required";

    [ValidationCodeMetadata(
        Description = "Identifier must be at least 3 characters long.",
        Conditions = "Identifier string length is less than 3 characters.",
        Distinctions = "Field-level validation error for minimum login identifier length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdentifierTooShort = "User.Identifier.TooShort";

    [ValidationCodeMetadata(
        Description = "Identifier exceeds maximum allowed length.",
        Conditions = "Identifier string length is greater than allowed maximum length (50 for username, 256 for email).",
        Distinctions = "Field-level validation error for maximum login identifier length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdentifierTooLong = "User.Identifier.TooLong";

    [ValidationCodeMetadata(
        Description = "Identifier format is invalid.",
        Conditions = "Identifier is neither a valid username nor a valid email address.",
        Distinctions = "Field-level validation error for login identifier format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdentifierInvalidFormat = "User.Identifier.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Email is required.",
        Conditions = "Email field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for user email.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EmailRequired = "User.Email.Required";

    [ValidationCodeMetadata(
        Description = "Email address format is invalid.",
        Conditions = "Email string does not match standard RFC email address format.",
        Distinctions = "Field-level validation error for user email format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EmailInvalidFormat = "User.Email.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Email must not exceed 256 characters.",
        Conditions = "Email string length is greater than 256 characters.",
        Distinctions = "Field-level validation error for maximum email length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EmailTooLong = "User.Email.TooLong";

    [ValidationCodeMetadata(
        Description = "Password is required.",
        Conditions = "Password field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for user password.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordRequired = "User.Password.Required";

    [ValidationCodeMetadata(
        Description = "Password must be at least 8 characters long.",
        Conditions = "Password string length is less than 8 characters.",
        Distinctions = "Field-level validation error for minimum password length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordTooShort = "User.Password.TooShort";

    [ValidationCodeMetadata(
        Description = "Password must contain at least one uppercase letter.",
        Conditions = "Password string lacks an uppercase ASCII character.",
        Distinctions = "Field-level validation error for password uppercase rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordMissingUppercase = "User.Password.MissingUppercase";

    [ValidationCodeMetadata(
        Description = "Password must contain at least one lowercase letter.",
        Conditions = "Password string lacks a lowercase ASCII character.",
        Distinctions = "Field-level validation error for password lowercase rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordMissingLowercase = "User.Password.MissingLowercase";

    [ValidationCodeMetadata(
        Description = "Password must contain at least one digit.",
        Conditions = "Password string lacks a numeric digit.",
        Distinctions = "Field-level validation error for password numeric digit rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordMissingDigit = "User.Password.MissingDigit";

    [ValidationCodeMetadata(
        Description = "Password must contain at least one special character from the allowed set (! ? * . @ # $ % ^ & + =).",
        Conditions = "Password string lacks a special character from the supported set (! ? * . @ # $ % ^ & + =).",
        Distinctions = "Field-level validation error for password special character rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PasswordMissingSpecialChar = "User.Password.MissingSpecialChar";

    [ValidationCodeMetadata(
        Description = "Full name is required.",
        Conditions = "Full name field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for user full name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FullNameRequired = "User.FullName.Required";

    [ValidationCodeMetadata(
        Description = "Full name must not exceed 100 characters.",
        Conditions = "Full name string length is greater than 100 characters.",
        Distinctions = "Field-level validation error for maximum full name length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FullNameTooLong = "User.FullName.TooLong";

    [ValidationCodeMetadata(
        Description = "Phone number is required.",
        Conditions = "Phone number field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for required contact phone.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhoneNumberRequired = "User.PhoneNumber.Required";

    [ValidationCodeMetadata(
        Description = "Phone number must not exceed 20 characters.",
        Conditions = "Phone number string length is greater than 20 characters.",
        Distinctions = "Field-level validation error for maximum phone number length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhoneNumberTooLong = "User.PhoneNumber.TooLong";

    [ValidationCodeMetadata(
        Description = "Phone number format is invalid.",
        Conditions = "Phone number string does not match the valid phone regex format.",
        Distinctions = "Field-level validation error for phone number format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhoneNumberInvalidFormat = "User.PhoneNumber.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Current password is required.",
        Conditions = "Current password field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CurrentPasswordRequired = "User.CurrentPassword.Required";

    [ValidationCodeMetadata(
        Description = "New password is required.",
        Conditions = "New password field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordRequired = "User.NewPassword.Required";

    [ValidationCodeMetadata(
        Description = "New password must be at least 8 characters long.",
        Conditions = "New password string length is less than 8 characters.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordTooShort = "User.NewPassword.TooShort";

    [ValidationCodeMetadata(
        Description = "New password must contain at least one uppercase letter.",
        Conditions = "New password string lacks an uppercase ASCII character.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordMissingUppercase = "User.NewPassword.MissingUppercase";

    [ValidationCodeMetadata(
        Description = "New password must contain at least one lowercase letter.",
        Conditions = "New password string lacks a lowercase ASCII character.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordMissingLowercase = "User.NewPassword.MissingLowercase";

    [ValidationCodeMetadata(
        Description = "New password must contain at least one digit.",
        Conditions = "New password string lacks a numeric digit.",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordMissingDigit = "User.NewPassword.MissingDigit";

    [ValidationCodeMetadata(
        Description = "New password must contain at least one special character from the allowed set (! ? * . @ # $ % ^ & + =).",
        Conditions = "New password string lacks a special character from the supported set (! ? * . @ # $ % ^ & + =).",
        Distinctions = "Field-level validation error for change password request.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordMissingSpecialChar = "User.NewPassword.MissingSpecialChar";

    [ValidationCodeMetadata(
        Description = "New password cannot be the same as the current password.",
        Conditions = "New password provided is identical to the current password.",
        Distinctions = "Field-level validation error preventing reusing the immediate current password.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewPasswordSameAsCurrent = "User.NewPassword.SameAsCurrent";

    [ValidationCodeMetadata(
        Description = "User ID is required.",
        Conditions = "User ID route or query parameter is empty (Guid.Empty).",
        Distinctions = "Field-level validation error for target user identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "User.Id.Required";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "Active status boolean field is missing or null.",
        Distinctions = "Field-level validation error for updating user status.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IsActiveRequired = "User.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Orchard ID is required.",
        Conditions = "Orchard ID parameter is empty (Guid.Empty).",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "User.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Reason is required.",
        Conditions = "Reason string field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for administrative operations requiring justification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "User.Reason.Required";

    [ValidationCodeMetadata(
        Description = "Reason must not exceed 500 characters.",
        Conditions = "Reason string length exceeds 500 characters.",
        Distinctions = "Field-level validation error for administrative operations reason length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "User.Reason.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "Row version field is missing, null, or empty.",
        Distinctions = "Field-level validation error for the required concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "User.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Owner identity verification must be confirmed.",
        Conditions = "The representative has not explicitly confirmed identity verification before resetting access.",
        Distinctions = "Field-level validation for administrative password reset, not authentication of the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdentityVerifiedRequired = "User.IdentityVerified.Required";
}
