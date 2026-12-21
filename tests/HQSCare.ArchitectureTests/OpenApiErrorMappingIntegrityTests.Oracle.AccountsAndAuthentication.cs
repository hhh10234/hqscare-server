using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Notifications.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateAccountsAndAuthenticationOracle() => new()
    {
        ["Users_CreateOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.CreateOrchardOwnerAsync),
            OperationId = "Users_CreateOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Username.Required", "validationErrorItem"),
                    ("User.Username.TooShort", "validationErrorItem"),
                    ("User.Username.TooLong", "validationErrorItem"),
                    ("User.Username.InvalidFormat", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.Password.Required", "validationErrorItem"),
                    ("User.Password.TooShort", "validationErrorItem"),
                    ("User.Password.MissingUppercase", "validationErrorItem"),
                    ("User.Password.MissingLowercase", "validationErrorItem"),
                    ("User.Password.MissingDigit", "validationErrorItem"),
                    ("User.Password.MissingSpecialChar", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("User.UsernameAlreadyExists", "errorCode"),
                    ("User.EmailAlreadyExists", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Auth_Login"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.LoginAsync),
            OperationId = "Auth_Login",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Identifier.Required", "validationErrorItem"),
                    ("User.Identifier.TooShort", "validationErrorItem"),
                    ("User.Identifier.TooLong", "validationErrorItem"),
                    ("User.Identifier.InvalidFormat", "validationErrorItem"),
                    ("User.Password.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("User.InvalidCredentials", "errorCode")
                ],
                [403] =
                [
                    ("User.AccountLockedTemporarily", "errorCode"),
                    ("User.AccountLocked", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },

        ["Auth_RefreshToken"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.RefreshTokenAsync),
            OperationId = "Auth_RefreshToken",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.RefreshToken.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.InvalidRefreshToken", "errorCode"),
                    ("Auth.RefreshTokenReused", "errorCode")
                ],
                [403] =
                [
                    ("User.AccountLocked", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },

        ["Auth_Logout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.LogoutAsync),
            OperationId = "Auth_Logout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.RefreshToken.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Auth_RequestPasswordReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.RequestPasswordResetAsync),
            OperationId = "Auth_RequestPasswordReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },

        ["Auth_ConfirmAccessReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.ConfirmAccessResetAsync),
            OperationId = "Auth_ConfirmAccessReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.AccessResetToken.Required", "validationErrorItem"),
                    ("Auth.AccessResetToken.InvalidFormat", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem"),
                    ("User.NewPassword.SameAsCurrent", "validationErrorItem"),
                    ("User.InvalidAccessResetToken", "both")
                ],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },

        ["Auth_ConfirmPasswordReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.ConfirmPasswordResetAsync),
            OperationId = "Auth_ConfirmPasswordReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("Auth.PasswordResetCode.Required", "validationErrorItem"),
                    ("Auth.PasswordResetCode.InvalidFormat", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.InvalidPasswordResetCode", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },

        ["Account_GetMyProfile"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.GetMyProfileAsync),
            OperationId = "Account_GetMyProfile",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge"],
            StatusErrors = new()
            {
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ]
            }
        },

        ["Account_UpdateProfile"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.UpdateProfileAsync),
            OperationId = "Account_UpdateProfile",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Account_RequestRecoveryEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.RequestRecoveryEmailChangeAsync),
            OperationId = "Account_RequestRecoveryEmailChange",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyExists", "errorCode"), ("User.EmailChangeCooldown", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },

        ["Account_ConfirmRecoveryEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ConfirmRecoveryEmailChangeAsync),
            OperationId = "Account_ConfirmRecoveryEmailChange",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem"),
                    ("User.Code.Required", "validationErrorItem"),
                    ("User.Code.InvalidFormat", "validationErrorItem"),
                    ("User.InvalidEmailChangeCode", "both")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("Common.UniqueConstraintViolation", "errorCode"), ("User.EmailAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },

        ["Account_RequestEmailVerification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.RequestEmailVerificationAsync),
            OperationId = "Account_RequestEmailVerification",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyVerified", "errorCode"), ("User.EmailVerificationCooldown", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },

        ["Account_ConfirmEmailVerification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ConfirmEmailVerificationAsync),
            OperationId = "Account_ConfirmEmailVerification",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem"),
                    ("User.Code.Required", "validationErrorItem"),
                    ("User.Code.InvalidFormat", "validationErrorItem"),
                    ("User.InvalidEmailVerificationCode", "both")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyVerified", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },

        ["Account_ChangePassword"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ChangePasswordAsync),
            OperationId = "Account_ChangePassword",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.CurrentPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem"),
                    ("User.NewPassword.SameAsCurrent", "validationErrorItem"),
                    ("User.InvalidCurrentPassword", "both")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Users_GetOrchardOwnersPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetOrchardOwnersPagedAsync),
            OperationId = "Users_GetOrchardOwnersPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["Users_GetOrchardOwnerById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetOrchardOwnerByIdAsync),
            OperationId = "Users_GetOrchardOwnerById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ]
            }
        },

        ["Users_RequestOrchardOwnerEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.RequestOrchardOwnerEmailChangeAsync),
            OperationId = "Users_RequestOrchardOwnerEmailChange",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.AccountInactive", "errorCode"),
                    ("User.EmailUnchanged", "errorCode"),
                    ("User.EmailAlreadyExists", "errorCode"),
                    ("User.EmailChangeCooldown", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Users_ToggleOrchardOwnerStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.ToggleOrchardOwnerStatusAsync),
            OperationId = "Users_ToggleOrchardOwnerStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.IsActive.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode"),
                    ("User.CannotModifyNonOrchardOwner", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.StatusAlreadySet", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Users_UpdateOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.UpdateOrchardOwnerAsync),
            OperationId = "Users_UpdateOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Users_ResetOrchardOwnerAccess"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.ResetOrchardOwnerAccessAsync),
            OperationId = "Users_ResetOrchardOwnerAccess",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.IdentityVerified.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.AccountInactive", "errorCode"), ("User.ContactEmailNotVerified", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] = [("User.AccessResetDeliveryFailed", "errorCode")]
            }
        },

        ["Users_UnlockOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.UnlockOrchardOwnerAsync),
            OperationId = "Users_UnlockOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.AccountNotLocked", "errorCode"),
                    ("User.AccountInactive", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Notifications_DeleteNotification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(NotificationsController),
            ActionMethodName = nameof(NotificationsController.DeleteNotificationAsync),
            OperationId = "Notifications_DeleteNotification",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Notification.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    ("Notification.NotFound", "errorCode")
                ],
            }
        },
        ["Notifications_GetNotifications"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(NotificationsController),
            ActionMethodName = nameof(NotificationsController.GetNotificationsAsync),
            OperationId = "Notifications_GetNotifications",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ]
            }
        },

        ["Notifications_OpenNotification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(NotificationsController),
            ActionMethodName = nameof(NotificationsController.OpenNotificationAsync),
            OperationId = "Notifications_OpenNotification",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (NotificationValidationCodes.IdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    (NotificationErrors.NotFoundCode, "errorCode")
                ]
            }
        },
    };
}
