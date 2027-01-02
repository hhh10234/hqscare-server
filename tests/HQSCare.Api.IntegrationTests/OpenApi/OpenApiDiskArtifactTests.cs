using System.Globalization;
using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Api.OpenApi;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.OpenApi;

[TestFixture]
public class OpenApiDiskArtifactTests
{
    private static readonly string[] _expectedReplaceRequired = ["currentPlantId", "varietyId", "plantingDate"];
    private static readonly string[] _expectedChangeStatusRequired = ["newStatus", "effectiveDate", "reason"];

    private static readonly string[] _expectedBaselineCodes =
    [
        // Domain - Baseline (13)
        "User.NotFound",
        "User.UsernameAlreadyExists",
        "User.EmailAlreadyExists",
        "User.InvalidCredentials",
        "User.AccountLocked",
        "User.AccountLockedTemporarily",
        "User.CannotDeactivateSelf",
        "User.CannotDeleteSelf",
        "User.InvalidCurrentPassword",

        // UC005-009 domain additions
        "User.PhoneNumberAlreadyExists",
        "User.AccountNotLocked",
        "User.AccountInactive",
        "User.StatusAlreadySet",
        "User.CannotModifyNonOrchardOwner",
        "Auth.InvalidRefreshToken",
        "Auth.RefreshTokenReused",
        "Common.ConcurrencyConflict",
        "Common.UniqueConstraintViolation",

        // Domain - Phase 1 Master Data & Orchards (20)
        "MemberOrchard.NotFound",
        "MemberOrchard.AlreadyHasOwner",
        "MemberOrchard.InvalidBoundaryGeometry",
        "MemberOrchard.InvalidBoundarySrid",
        "MemberOrchard.AlreadyInactive",
        "MemberOrchard.AlreadyActive",
        "MemberOrchard.ReasonRequired",
        "MemberOrchard.InvalidOwnerId",
        "FruitType.NotFound",
        "FruitType.AlreadyInactive",
        "FruitType.AlreadyActive",
        "Variety.NotFound",
        "Variety.AlreadyInactive",
        "Variety.AlreadyActive",
        "Unit.NotFound",
        "Unit.AlreadyInactive",
        "Unit.AlreadyActive",
        "InputProduct.NotFound",
        "InputProduct.AlreadyInactive",
        "InputProduct.AlreadyActive",

        // Application (34)
        "Common.ValidationFailed",
        "Common.Validation",
        "Common.PageNumber.OutOfRange",
        "Common.PageSize.OutOfRange",
        "Common.SearchTerm.TooLong",
        "Auth.RefreshToken.Required",
        "User.Username.Required",
        "User.Username.TooShort",
        "User.Username.TooLong",
        "User.Username.InvalidFormat",
        "User.Email.Required",
        "User.Email.InvalidFormat",
        "User.Email.TooLong",
        "User.Password.Required",
        "User.Password.TooShort",
        "User.Password.MissingUppercase",
        "User.Password.MissingLowercase",
        "User.Password.MissingDigit",
        "User.Password.MissingSpecialChar",
        "User.FullName.Required",
        "User.FullName.TooLong",
        "User.PhoneNumber.TooLong",
        "User.PhoneNumber.InvalidFormat",
        "User.OrchardId.Required",
        "User.CurrentPassword.Required",
        "User.NewPassword.Required",
        "User.NewPassword.TooShort",
        "User.NewPassword.MissingUppercase",
        "User.NewPassword.MissingLowercase",
        "User.NewPassword.MissingDigit",
        "User.NewPassword.MissingSpecialChar",
        "User.NewPassword.SameAsCurrent",
        "User.Id.Required",
        "User.IsActive.Required",

        // UC005-009 validation additions
        "User.Identifier.Required",
        "User.Identifier.TooShort",
        "User.Identifier.TooLong",
        "User.Identifier.InvalidFormat",
        "User.PhoneNumber.Required",
        "User.Reason.Required",
        "User.Reason.TooLong",
        "User.RowVersion.Required",

        // Api (10)
        "Common.InvalidJsonFormat",
        "Common.InvalidInputType",
        "Common.InvalidInput",
        "Common.UnexpectedError",
        "Auth.Unauthorized",
        "Auth.Forbidden",
        "Common.EndpointNotFound",
        "Common.MethodNotAllowed",
        "Common.UnsupportedMediaType",
        "Common.TooManyRequests"
    ];

    private static readonly string[] _expectedProfiles =
    [
        "common-model-binding-body",
        "common-model-binding-query",
        "common-validation-behaviour",
        "common-auth-challenge",
        "common-authz-forbid",
        "common-rate-limiting",
        "common-uow-concurrency",
        "common-uow-unique-constraint",
        "common-content-negotiation",
        "global-unmatched-routing",
        "global-unhandled-exception"
    ];

    private static readonly string[] _expectedUc035Codes =
    [
        // UC-035 Delta Domain Codes (3)
        "PlantingRow.CannotDeleteWithHistory",
        "PlantingRow.RowCodeAlreadyExists",
        "PlantingRow.DistanceCalculationFailed",

        // UC-035 Delta Application Validation Codes (11)
        "PlantingRow.OrchardId.Required",
        "PlantingRow.ZoneId.Required",
        "PlantingRow.RowId.Required",
        "PlantingRow.RowCode.Required",
        "PlantingRow.RowCode.TooLong",
        "PlantingRow.RowName.Required",
        "PlantingRow.RowName.TooLong",
        "PlantingRow.RowLineGeometry.Required",
        "PlantingRow.RowLineGeometry.InvalidFormat",
        "PlantingRow.RowVersion.Required",
        "PlantingRow.RowVersion.InvalidFormat"
    ];

    private static readonly Dictionary<string, (string Method, string Path, bool HasBody)> _expectedScopedOperations = new(StringComparer.Ordinal)
    {
        ["Users_CreateOrchardOwner"] = ("post", "/api/orchard-owners", true),
        ["Auth_Login"] = ("post", "/api/auth/login", true),
        ["Auth_RefreshToken"] = ("post", "/api/auth/refresh-token", true),
        ["Auth_Logout"] = ("post", "/api/auth/logout", true),
        ["Auth_RequestPasswordReset"] = ("post", "/api/auth/password-reset/request", true),
        ["Auth_ConfirmPasswordReset"] = ("post", "/api/auth/password-reset/confirm", true),
        ["Account_GetMyProfile"] = ("get", "/api/account/me", false),
        ["Account_UpdateProfile"] = ("put", "/api/account/me", true),
        ["Account_ChangePassword"] = ("post", "/api/account/change-password", true),
        ["Users_GetOrchardOwnersPaged"] = ("get", "/api/orchard-owners", false),
        ["Users_GetOrchardOwnerById"] = ("get", "/api/orchard-owners/{id}", false),
        ["Users_ToggleOrchardOwnerStatus"] = ("put", "/api/orchard-owners/{id}/status", true),
        ["Users_UnlockOrchardOwner"] = ("post", "/api/orchard-owners/{id}/unlock", true),
        ["Users_UpdateOrchardOwner"] = ("put", "/api/orchard-owners/{id}", true),
        ["MemberOrchards_GetAvailable"] = ("get", "/api/member-orchards/available", false),
        ["Plants_ChangeStatus"] = ("post", "/api/plants/{id}/status-changes", true),
        ["Plants_Replace"] = ("post", "/api/plants/positions/{positionId}/replacements", true),
        ["OrchardMap_GetMap"] = ("get", "/api/orchardmap", false),
        ["OrchardMap_Search"] = ("get", "/api/orchardmap/search", false),
        ["Plants_GetById"] = ("get", "/api/plants/{id}", false),
        ["Plants_GetPositionHistory"] = ("get", "/api/plants/positions/{positionId}/history", false)
    };

    private static readonly Dictionary<string, Dictionary<int, string[]>> _expectedAppliedProfiles = new(StringComparer.Ordinal)
    {
        ["Users_CreateOrchardOwner"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [409] = ["common-uow-unique-constraint"],
            [415] = ["common-content-negotiation"]
        },
        ["Auth_Login"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = [],
            [403] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"],
            [429] = ["common-rate-limiting"]
        },
        ["Auth_RefreshToken"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = [],
            [403] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"],
            [429] = ["common-rate-limiting"]
        },
        ["Auth_Logout"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Auth_RequestPasswordReset"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [409] = ["common-uow-concurrency", "common-uow-unique-constraint"],
            [415] = ["common-content-negotiation"],
            [429] = ["common-rate-limiting"]
        },
        ["Auth_ConfirmPasswordReset"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"],
            [429] = ["common-rate-limiting"]
        },
        ["Account_GetMyProfile"] = new()
        {
            [401] = ["common-auth-challenge"],
            [404] = []
        },
        ["Account_UpdateProfile"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Account_ChangePassword"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [404] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Users_GetOrchardOwnersPaged"] = new()
        {
            [400] = ["common-model-binding-query", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"]
        },
        ["Users_GetOrchardOwnerById"] = new()
        {
            [400] = ["common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = []
        },
        ["Users_ToggleOrchardOwnerStatus"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Users_UnlockOrchardOwner"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Users_UpdateOrchardOwner"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency", "common-uow-unique-constraint"],
            [415] = ["common-content-negotiation"]
        },
        ["MemberOrchards_GetAvailable"] = new()
        {
            [400] = ["common-model-binding-query", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"]
        },
        ["Plants_ChangeStatus"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency"],
            [415] = ["common-content-negotiation"]
        },
        ["Plants_Replace"] = new()
        {
            [400] = ["common-model-binding-body", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = [],
            [409] = ["common-uow-concurrency", "common-uow-unique-constraint"],
            [415] = ["common-content-negotiation"]
        },
        ["OrchardMap_GetMap"] = new()
        {
            [400] = ["common-model-binding-query", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = []
        },
        ["OrchardMap_Search"] = new()
        {
            [400] = ["common-model-binding-query", "common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = []
        },
        ["Plants_GetById"] = new()
        {
            [400] = ["common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = []
        },
        ["Plants_GetPositionHistory"] = new()
        {
            [400] = ["common-validation-behaviour"],
            [401] = ["common-auth-challenge"],
            [403] = ["common-authz-forbid"],
            [404] = []
        }
    };

    private static readonly Dictionary<string, Dictionary<int, (string Code, string Location, string Source, string? OverrideConditions)[]>> _independentExpectedOracle = new(StringComparer.Ordinal)
    {
        ["Users_CreateOrchardOwner"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Username.Required", "validationErrorItem", "operation", null),
                ("User.Username.TooShort", "validationErrorItem", "operation", null),
                ("User.Username.TooLong", "validationErrorItem", "operation", null),
                ("User.Username.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.Email.Required", "validationErrorItem", "operation", null),
                ("User.Email.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.Email.TooLong", "validationErrorItem", "operation", null),
                ("User.Password.Required", "validationErrorItem", "operation", null),
                ("User.Password.TooShort", "validationErrorItem", "operation", null),
                ("User.Password.MissingUppercase", "validationErrorItem", "operation", null),
                ("User.Password.MissingLowercase", "validationErrorItem", "operation", null),
                ("User.Password.MissingDigit", "validationErrorItem", "operation", null),
                ("User.Password.MissingSpecialChar", "validationErrorItem", "operation", null),
                ("User.FullName.Required", "validationErrorItem", "operation", null),
                ("User.FullName.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.Required", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.InvalidFormat", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [409] =
            [
                ("Common.UniqueConstraintViolation", "errorCode", "profile", null),
                ("User.PhoneNumberAlreadyExists", "errorCode", "operation", "A user with this phone number already exists."),
                ("User.UsernameAlreadyExists", "errorCode", "operation", "A user with this username already exists."),
                ("User.EmailAlreadyExists", "errorCode", "operation", "A user with this email address already exists.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Auth_Login"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Identifier.Required", "validationErrorItem", "operation", null),
                ("User.Identifier.TooShort", "validationErrorItem", "operation", null),
                ("User.Identifier.TooLong", "validationErrorItem", "operation", null),
                ("User.Identifier.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.Password.Required", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("User.InvalidCredentials", "errorCode", "operation", "Authentication failed due to incorrect username or password combination.")
            ],
            [403] =
            [
                ("User.AccountLockedTemporarily", "errorCode", "operation", "Consecutive failed login attempts reached or exceeded the configured lockout threshold."),
                ("User.AccountLocked", "errorCode", "operation", "User account has isActive = false set administratively.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ],
            [429] =
            [
                ("Common.TooManyRequests", "errorCode", "profile", null)
            ]
        },
        ["Auth_RefreshToken"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Auth.RefreshToken.Required", "validationErrorItem", "operation", "Body parameter refreshToken is null, empty, or whitespace.")
            ],
            [401] =
            [
                ("Auth.InvalidRefreshToken", "errorCode", "operation", "Refresh token is not found, expired, or invalidated by user-wide revocation or session logout (distinct from token reuse)."),
                ("Auth.RefreshTokenReused", "errorCode", "operation", "A revoked or previously used refresh token was presented, indicating potential token theft.")
            ],
            [403] =
            [
                ("User.AccountLocked", "errorCode", "operation", "User account has isActive = false set administratively.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ],
            [429] =
            [
                ("Common.TooManyRequests", "errorCode", "profile", null)
            ]
        },
        ["Auth_Logout"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Auth.RefreshToken.Required", "validationErrorItem", "operation", "Body parameter refreshToken is null, empty, or whitespace.")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Auth_RequestPasswordReset"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Email.Required", "validationErrorItem", "operation", null),
                ("User.Email.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.Email.TooLong", "validationErrorItem", "operation", null)
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("Common.UniqueConstraintViolation", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ],
            [429] =
            [
                ("Common.TooManyRequests", "errorCode", "profile", null)
            ]
        },
        ["Auth_ConfirmPasswordReset"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Email.Required", "validationErrorItem", "operation", null),
                ("User.Email.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.Email.TooLong", "validationErrorItem", "operation", null),
                ("Auth.PasswordResetCode.Required", "validationErrorItem", "operation", null),
                ("Auth.PasswordResetCode.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.NewPassword.Required", "validationErrorItem", "operation", null),
                ("User.NewPassword.TooShort", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingUppercase", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingLowercase", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingDigit", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingSpecialChar", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.InvalidPasswordResetCode", "errorCode", "operation", "The password reset code is invalid, expired, or has exceeded the maximum number of attempts.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ],
            [429] =
            [
                ("Common.TooManyRequests", "errorCode", "profile", null)
            ]
        },
        ["Account_GetMyProfile"] = new()
        {
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The user profile corresponding to the authenticated user ID was not found.")
            ]
        },
        ["Account_UpdateProfile"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.FullName.Required", "validationErrorItem", "operation", null),
                ("User.FullName.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.Required", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.RowVersion.Required", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The user profile to update was not found in the database.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("User.PhoneNumberAlreadyExists", "errorCode", "operation", "A user with this phone number already exists.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Account_ChangePassword"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.CurrentPassword.Required", "validationErrorItem", "operation", null),
                ("User.NewPassword.Required", "validationErrorItem", "operation", null),
                ("User.NewPassword.TooShort", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingUppercase", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingLowercase", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingDigit", "validationErrorItem", "operation", null),
                ("User.NewPassword.MissingSpecialChar", "validationErrorItem", "operation", null),
                ("User.NewPassword.SameAsCurrent", "validationErrorItem", "operation", null),
                ("User.InvalidCurrentPassword", "both", "operation", "Password change request where the provided current password does not match the stored hash.")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The user record for password change was not found in the database.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null)
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Users_GetOrchardOwnersPaged"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Common.PageNumber.OutOfRange", "validationErrorItem", "operation", null),
                ("Common.PageSize.OutOfRange", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ]
        },
        ["Users_GetOrchardOwnerById"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Id.Required", "validationErrorItem", "operation", "User ID route or query parameter is empty (Guid.Empty).")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The requested user ID does not exist in the database or has been soft-deleted.")
            ]
        },
        ["Users_ToggleOrchardOwnerStatus"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Id.Required", "validationErrorItem", "operation", null),
                ("User.IsActive.Required", "validationErrorItem", "operation", null),
                ("User.Reason.Required", "validationErrorItem", "operation", null),
                ("User.Reason.TooLong", "validationErrorItem", "operation", null),
                ("User.RowVersion.Required", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null),
                ("User.CannotModifyNonOrchardOwner", "errorCode", "operation", "Only orchard owner accounts can be managed via this endpoint.")
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The target user ID to update active status was not found.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("User.StatusAlreadySet", "errorCode", "operation", "The account already has the requested status.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Users_UnlockOrchardOwner"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Id.Required", "validationErrorItem", "operation", null),
                ("User.Reason.Required", "validationErrorItem", "operation", null),
                ("User.Reason.TooLong", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null),
                ("User.CannotModifyNonOrchardOwner", "errorCode", "operation", "Only orchard owner accounts can be managed via this endpoint.")
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The target user ID to unlock was not found.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("User.AccountNotLocked", "errorCode", "operation", "The account is not currently locked."),
                ("User.AccountInactive", "errorCode", "operation", "The account must be activated before it can be unlocked.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Users_UpdateOrchardOwner"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("User.Id.Required", "validationErrorItem", "operation", null),
                ("User.FullName.Required", "validationErrorItem", "operation", null),
                ("User.FullName.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.Required", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.TooLong", "validationErrorItem", "operation", null),
                ("User.PhoneNumber.InvalidFormat", "validationErrorItem", "operation", null),
                ("User.RowVersion.Required", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null),
                ("User.CannotModifyNonOrchardOwner", "errorCode", "operation", "Only orchard owner accounts can be managed via this endpoint.")
            ],
            [404] =
            [
                ("User.NotFound", "errorCode", "operation", "The target user ID to update was not found.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("Common.UniqueConstraintViolation", "errorCode", "profile", null),
                ("User.PhoneNumberAlreadyExists", "errorCode", "operation", "A user with this phone number already exists.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["MemberOrchards_GetAvailable"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Common.PageNumber.OutOfRange", "validationErrorItem", "operation", null),
                ("Common.PageSize.OutOfRange", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ]
        },
        ["Plants_ChangeStatus"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Plant.Id.Required", "validationErrorItem", "operation", null),
                ("Plant.RowVersion.Required", "validationErrorItem", "operation", null),
                ("Plant.RowVersion.InvalidFormat", "validationErrorItem", "operation", null),
                ("Plant.NewStatus.Required", "validationErrorItem", "operation", null),
                ("Plant.NewStatus.InvalidValue", "validationErrorItem", "operation", null),
                ("Plant.EffectiveDate.Required", "validationErrorItem", "operation", null),
                ("Plant.Reason.Required", "validationErrorItem", "operation", null),
                ("Plant.Reason.TooLong", "validationErrorItem", "operation", null),
                ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem", "operation", null),
                ("Plant.StatusEffectiveDateBeforePlantingDate", "both", "operation", "The effective date is earlier than the plant's planting date."),
                ("Plant.StatusEffectiveDateInFuture", "both", "operation", "The effective date is after today in Vietnam time (UTC+7).")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("Plant.NotFound", "errorCode", "operation", "The plant does not exist or belongs to another owner's orchard.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("Plant.CannotChangeTerminalPlant", "errorCode", "operation", "The plant has already ended (Dead, Removed or Ended)."),
                ("Plant.OpenTasksNotConfirmed", "errorCode", "operation", "Open care or corrective tasks target the plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them."),
                ("MemberOrchard.OrchardInactive", "errorCode", "operation", "The orchard owning the plant is inactive.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["Plants_Replace"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidJsonFormat", "validationErrorItem", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Plant.PlantPositionId.Required", "validationErrorItem", "operation", null),
                ("Plant.RowVersion.Required", "validationErrorItem", "operation", null),
                ("Plant.RowVersion.InvalidFormat", "validationErrorItem", "operation", null),
                ("Plant.RowVersion.NotAllowed", "validationErrorItem", "operation", null),
                ("Plant.VarietyId.Required", "validationErrorItem", "operation", null),
                ("Plant.PlantingDate.Required", "validationErrorItem", "operation", null),
                ("Plant.Reason.TooLong", "validationErrorItem", "operation", null),
                ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem", "operation", null),
                ("Plant.PlantingDateInFuture", "both", "operation", "The new planting date is after today in Vietnam time (UTC+7)."),
                ("Plant.StatusReasonRequired", "both", "operation", "The position still has an active plant and no reason was given for ending it."),
                ("Plant.StatusEffectiveDateBeforePlantingDate", "both", "operation", "The new planting date is earlier than the active old plant's planting date."),
                ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both", "operation", "The new planting date is earlier than the date the already-ended old plant ended.")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("PlantPosition.NotFound", "errorCode", "operation", "The plant position does not exist or belongs to another owner's orchard."),
                ("Variety.NotFound", "errorCode", "operation", "The variety does not exist.")
            ],
            [409] =
            [
                ("Common.ConcurrencyConflict", "errorCode", "profile", null),
                ("Common.UniqueConstraintViolation", "errorCode", "profile", null),
                ("Plant.NoPlantToReplace", "errorCode", "operation", "The position has never had a plant; register a plant instead."),
                ("Plant.CurrentPlantChanged", "errorCode", "operation", "currentPlantId does not match the position's active plant (or the position has none); reload the position and confirm again."),
                ("Variety.Inactive", "errorCode", "operation", "The variety is retired."),
                ("Plant.OpenTasksNotConfirmed", "errorCode", "operation", "Open care or corrective tasks target the active old plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them."),
                ("MemberOrchard.OrchardInactive", "errorCode", "operation", "The orchard owning the position is inactive.")
            ],
            [415] =
            [
                ("Common.UnsupportedMediaType", "errorCode", "profile", null)
            ]
        },
        ["OrchardMap_GetMap"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("MemberOrchard.SelectionRequired", "errorCode", "operation", "The owner has multiple orchards, no explicit target, and no unambiguous first-boundary orchard."),
                ("OrchardMap.OrchardId.InvalidValue", "validationErrorItem", "operation", null),
                ("OrchardMap.Layers.InvalidValue", "validationErrorItem", "operation", null),
                ("OrchardMap.MinLongitude.Required", "validationErrorItem", "operation", null),
                ("OrchardMap.MinLatitude.Required", "validationErrorItem", "operation", null),
                ("OrchardMap.MaxLongitude.Required", "validationErrorItem", "operation", null),
                ("OrchardMap.MaxLatitude.Required", "validationErrorItem", "operation", null),
                ("OrchardMap.MinLongitude.OutOfRange", "validationErrorItem", "operation", null),
                ("OrchardMap.MinLatitude.OutOfRange", "validationErrorItem", "operation", null),
                ("OrchardMap.MaxLongitude.OutOfRange", "validationErrorItem", "operation", null),
                ("OrchardMap.MaxLatitude.OutOfRange", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("MemberOrchard.NotFoundForOwner", "errorCode", "operation", "The authenticated Orchard Owner has no matching owned orchard.")
            ]
        },
        ["OrchardMap_Search"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.InvalidInputType", "validationErrorItem", "profile", null),
                ("Common.InvalidInput", "validationErrorItem", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("MemberOrchard.SelectionRequired", "errorCode", "operation", "The owner has multiple orchards, no explicit target, and no unambiguous first-boundary orchard."),
                ("OrchardMap.OrchardId.InvalidValue", "validationErrorItem", "operation", null),
                ("OrchardMap.SearchTerm.Required", "validationErrorItem", "operation", null),
                ("Common.SearchTerm.TooLong", "validationErrorItem", "operation", null),
                ("OrchardMap.LifecycleStatuses.InvalidValue", "validationErrorItem", "operation", null),
                ("OrchardMap.ObjectTypes.InvalidValue", "validationErrorItem", "operation", null),
                ("Common.FruitType.Unsupported", "validationErrorItem", "operation", null)
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("MemberOrchard.NotFoundForOwner", "errorCode", "operation", "The authenticated Orchard Owner has no matching owned orchard.")
            ]
        },
        ["Plants_GetById"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Plant.Id.Required", "validationErrorItem", "operation", "Plant ID route parameter is empty (Guid.Empty).")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("Plant.NotFound", "errorCode", "operation", "The plant does not exist or does not belong to the authenticated owner's orchard.")
            ]
        },
        ["Plants_GetPositionHistory"] = new()
        {
            [400] =
            [
                ("Common.ValidationFailed", "errorCode", "profile", null),
                ("Common.Validation", "validationErrorItem", "profile", null),
                ("Plant.PlantPositionId.Required", "validationErrorItem", "operation", "Plant position ID route parameter is empty (Guid.Empty).")
            ],
            [401] =
            [
                ("Auth.Unauthorized", "errorCode", "profile", null)
            ],
            [403] =
            [
                ("Auth.Forbidden", "errorCode", "profile", null)
            ],
            [404] =
            [
                ("PlantPosition.NotFound", "errorCode", "operation", "The plant position does not exist or does not belong to the authenticated owner's orchard.")
            ]
        }
    };

    private static string ResolveArtifactPath([System.Runtime.CompilerServices.CallerFilePath] string sourcePath = "")
    {
        if (OperatingSystem.IsLinux() && File.Exists("/.dockerenv") && File.Exists("/test-content/openapi.json"))
        {
            return "/test-content/openapi.json";
        }

        // The test host and isolated build output can both be outside the source tree.
        var current = new DirectoryInfo(Path.GetDirectoryName(sourcePath)!);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Api", "openapi.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new FileNotFoundException("The contract artifact could not be located from the test source tree.");
    }

    private static JsonDocument LoadDiskArtifact()
    {
        var path = ResolveArtifactPath();
        Assert.That(File.Exists(path), Is.True, $"Artifact openapi.json must exist at '{path}'.");
        var json = File.ReadAllText(path);
        return JsonDocument.Parse(json);
    }

    [Test]
    public void ArtifactOnDisk_MustExist_And_BeValidOpenApi31()
    {
        using var doc = LoadDiskArtifact();
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.TryGetProperty("openapi", out var openapi), Is.True);
            Assert.That(openapi.GetString(), Does.StartWith("3."));
            Assert.That(root.TryGetProperty("info", out var info), Is.True);
            Assert.That(info.TryGetProperty("title", out var title), Is.True);
            Assert.That(title.GetString(), Does.Contain("HQSCare.Api"));
        });
    }

    [Test]
    public void RootErrorCatalog_MustDeclareAuthoritativeCodesAndExpectedProfiles()
    {
        using var doc = LoadDiskArtifact();
        var root = doc.RootElement;

        Assert.That(root.TryGetProperty("x-error-catalog", out var catalog), Is.True,
            "Root openapi.json must declare 'x-error-catalog'.");

        Assert.That(catalog.TryGetProperty("codes", out var codes), Is.True);
        Assert.That(catalog.TryGetProperty("profiles", out var profiles), Is.True);

        var codeProperties = codes.EnumerateObject().Select(p => p.Name).ToList();
        var profileProperties = profiles.EnumerateObject().Select(p => p.Name).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(codeProperties, Is.EquivalentTo(OpenApiErrorCatalogDiscovery.DiscoverAllCodes().Keys),
                "Root error catalog must contain exactly the authoritative error codes.");

            foreach (var expectedCode in _expectedBaselineCodes)
            {
                Assert.That(codeProperties, Does.Contain(expectedCode),
                    $"Catalog must declare code '{expectedCode}'.");
            }

            foreach (var uc035Code in _expectedUc035Codes)
            {
                Assert.That(codeProperties, Does.Contain(uc035Code),
                    $"Catalog must declare UC-035 code '{uc035Code}'.");
            }

            Assert.That(profileProperties, Has.Count.EqualTo(11),
                "Root x-error-catalog.profiles must contain exactly 11 profiles.");

            foreach (var expectedProfile in _expectedProfiles)
            {
                Assert.That(profileProperties, Does.Contain(expectedProfile),
                    $"Catalog must declare profile '{expectedProfile}'.");
            }
        });

        // Verify all 11 profiles match authoritative definitions
        var authoritativeProfiles = OpenApiCommonProfiles.GetProfiles();
        Assert.That(authoritativeProfiles, Has.Count.EqualTo(11));

        Assert.Multiple(() =>
        {
            foreach (var (profileName, expectedProfile) in authoritativeProfiles)
            {
                Assert.That(profiles.TryGetProperty(profileName, out var profileElem), Is.True,
                    $"Profile '{profileName}' must be present in root catalog profiles.");

                Assert.That(profileElem.GetProperty("name").GetString(), Is.EqualTo(expectedProfile.Name),
                    $"Profile '{profileName}' name mismatch.");
                Assert.That(profileElem.GetProperty("description").GetString(), Is.EqualTo(expectedProfile.Description),
                    $"Profile '{profileName}' description mismatch.");

                if (expectedProfile.HttpStatus.HasValue)
                {
                    Assert.That(profileElem.GetProperty("httpStatus").GetInt32(), Is.EqualTo(expectedProfile.HttpStatus.Value),
                        $"Profile '{profileName}' httpStatus mismatch.");
                }
                else
                {
                    Assert.That(profileElem.GetProperty("httpStatus").ValueKind, Is.EqualTo(JsonValueKind.Null),
                        $"Profile '{profileName}' httpStatus must be null.");
                }

                Assert.That(profileElem.TryGetProperty("codes", out var codesArr), Is.True,
                    $"Profile '{profileName}' must declare 'codes' array.");

                var actualRefs = codesArr.EnumerateArray()
                    .Select(c => (
                        Code: c.GetProperty("code").GetString()!,
                        Location: c.GetProperty("location").GetString()!,
                        DefaultHttpStatus: c.TryGetProperty("defaultHttpStatus", out var hs) && hs.ValueKind == JsonValueKind.Number ? hs.GetInt32() : (int?)null
                    ))
                    .ToList();

                var expectedRefs = expectedProfile.Codes
                    .Select(c => (c.Code, c.Location, c.DefaultHttpStatus))
                    .ToList();

                Assert.That(actualRefs, Is.EquivalentTo(expectedRefs),
                    $"Profile '{profileName}' codes list mismatch.");
            }
        });
    }

    [Test]
    public void RootErrorCatalog_MetadataSemantics_MustMatchAuthoritativeDefinitions()
    {
        using var doc = LoadDiskArtifact();
        var codes = doc.RootElement.GetProperty("x-error-catalog").GetProperty("codes");

        var authoritativeCodes = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        Assert.That(codes.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(authoritativeCodes.Keys),
            "Artifact and authoritative catalog must contain the same error codes.");

        // 1. Every code must match its authoritative metadata definition field by field
        Assert.Multiple(() =>
        {
            foreach (var (codeName, authEntry) in authoritativeCodes)
            {
                Assert.That(codes.TryGetProperty(codeName, out var val), Is.True,
                    $"Code '{codeName}' must be present in x-error-catalog.codes.");

                Assert.That(val.TryGetProperty("description", out var desc), Is.True, $"Code '{codeName}' must have description.");
                Assert.That(desc.GetString(), Is.EqualTo(authEntry.Description),
                    $"Code '{codeName}' description does not match authoritative definition.");

                Assert.That(val.TryGetProperty("conditions", out var cond), Is.True, $"Code '{codeName}' must have conditions.");
                Assert.That(cond.GetString(), Is.EqualTo(authEntry.Conditions),
                    $"Code '{codeName}' conditions do not match authoritative definition.");

                Assert.That(val.TryGetProperty("distinctions", out var dist), Is.True, $"Code '{codeName}' must have distinctions.");
                Assert.That(dist.GetString(), Is.EqualTo(authEntry.Distinctions),
                    $"Code '{codeName}' distinctions do not match authoritative definition.");

                Assert.That(val.TryGetProperty("defaultHttpStatus", out var status), Is.True, $"Code '{codeName}' must have defaultHttpStatus.");
                Assert.That(status.GetInt32(), Is.EqualTo(authEntry.DefaultHttpStatus),
                    $"Code '{codeName}' defaultHttpStatus does not match authoritative definition.");

                Assert.That(val.TryGetProperty("defaultLocation", out var loc), Is.True, $"Code '{codeName}' must have defaultLocation.");
                Assert.That(loc.GetString(), Is.EqualTo(authEntry.DefaultLocation),
                    $"Code '{codeName}' defaultLocation does not match authoritative definition.");
            }
        });

        // 2. Specific semantic invariants and anti-swapping checks
        var tempLock = codes.GetProperty("User.AccountLockedTemporarily");
        Assert.Multiple(() =>
        {
            Assert.That(tempLock.GetProperty("defaultHttpStatus").GetInt32(), Is.EqualTo(403));
            Assert.That(tempLock.GetProperty("conditions").GetString(), Does.Contain("consecutive failed login attempts").IgnoreCase);
            Assert.That(tempLock.GetProperty("distinctions").GetString(), Does.Contain("administrative deactivation"));
        });

        var adminLock = codes.GetProperty("User.AccountLocked");
        Assert.Multiple(() =>
        {
            Assert.That(adminLock.GetProperty("defaultHttpStatus").GetInt32(), Is.EqualTo(403));
            Assert.That(adminLock.GetProperty("conditions").GetString(), Does.Contain("isActive = false"));
            Assert.That(adminLock.GetProperty("distinctions").GetString(), Does.Contain("temporary rate-based lockout"));
        });

        var invalidRefresh = codes.GetProperty("Auth.InvalidRefreshToken");
        var reusedRefresh = codes.GetProperty("Auth.RefreshTokenReused");
        Assert.Multiple(() =>
        {
            Assert.That(invalidRefresh.GetProperty("defaultHttpStatus").GetInt32(), Is.EqualTo(401));
            Assert.That(invalidRefresh.GetProperty("conditions").GetString(), Does.Contain("Distinct from token reuse"));
            Assert.That(invalidRefresh.GetProperty("distinctions").GetString(), Does.Contain("Auth.RefreshTokenReused"));

            Assert.That(reusedRefresh.GetProperty("defaultHttpStatus").GetInt32(), Is.EqualTo(401));
            Assert.That(reusedRefresh.GetProperty("conditions").GetString(), Does.Contain("potential token theft"));
            Assert.That(reusedRefresh.GetProperty("distinctions").GetString(), Does.Contain("Triggers automatic revocation"));

            // Anti-swapping: ensure descriptions are distinct and not swapped
            Assert.That(invalidRefresh.GetProperty("description").GetString(),
                Is.Not.EqualTo(reusedRefresh.GetProperty("description").GetString()));
        });

        // Form-level "both" codes
        Assert.Multiple(() =>
        {
            Assert.That(codes.GetProperty("User.CannotDeactivateSelf").GetProperty("defaultLocation").GetString(), Is.EqualTo("both"));
            Assert.That(codes.GetProperty("User.CannotDeleteSelf").GetProperty("defaultLocation").GetString(), Is.EqualTo("both"));
            Assert.That(codes.GetProperty("User.InvalidCurrentPassword").GetProperty("defaultLocation").GetString(), Is.EqualTo("both"));
        });
    }

    [Test]
    public void ScopedOperations_MustDeclareCorrectStatusResponses_AndBodyEndpointsMustHave415()
    {
        using var doc = LoadDiskArtifact();
        var paths = doc.RootElement.GetProperty("paths");

        var body415Count = 0;

        foreach (var (opId, spec) in _expectedScopedOperations)
        {
            Assert.That(paths.TryGetProperty(spec.Path, out var pathItem), Is.True,
                $"Path '{spec.Path}' must exist in openapi.json.");

            Assert.That(pathItem.TryGetProperty(spec.Method, out var operation), Is.True,
                $"Method '{spec.Method}' must exist under '{spec.Path}'.");

            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo(opId),
                $"OperationId for '{spec.Method} {spec.Path}' must be '{opId}'.");

            var responses = operation.GetProperty("responses");

            if (opId == "Users_CreateOrchardOwner")
            {
                Assert.That(responses.TryGetProperty("404", out _), Is.False,
                    "Creating an independent owner account must not declare an orchard lookup response.");
            }

            if (spec.HasBody)
            {
                Assert.That(responses.TryGetProperty("415", out var resp415), Is.True,
                    $"Body operation '{opId}' must declare HTTP 415 response.");

                var content = resp415.GetProperty("content");
                Assert.That(content.TryGetProperty("application/problem+json", out var mediaType), Is.True,
                    $"Response 415 for '{opId}' must declare application/problem+json content.");

                Assert.That(mediaType.GetProperty("schema").GetProperty("$ref").GetString(),
                    Is.EqualTo("#/components/schemas/ProblemDetails"),
                    $"Response 415 for '{opId}' schema must reference ProblemDetails.");

                body415Count++;
            }
            else
            {
                Assert.That(responses.TryGetProperty("415", out _), Is.False,
                    $"Non-body operation '{opId}' must NOT declare HTTP 415 response.");
            }
        }

        // Baseline 11 body operations plus owner update and body-based unlock.
        Assert.That(body415Count, Is.EqualTo(13), "The 13 reviewed body endpoints must declare HTTP 415 response.");
    }

    [Test]
    public void AllOperationResponses_ResolvedTuples_MustMatchIndependentExpectedOracle()
    {
        using var doc = LoadDiskArtifact();
        var paths = doc.RootElement.GetProperty("paths");
        var authCodes = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        foreach (var (opId, expectedStatuses) in _independentExpectedOracle)
        {
            var spec = _expectedScopedOperations[opId];
            var operation = paths.GetProperty(spec.Path).GetProperty(spec.Method);
            var responses = operation.GetProperty("responses");

            foreach (var (statusCode, expectedTuples) in expectedStatuses)
            {
                var statusKey = statusCode.ToString(CultureInfo.InvariantCulture);
                Assert.That(responses.TryGetProperty(statusKey, out var response), Is.True,
                    $"Operation '{opId}' must declare response status '{statusKey}'.");

                Assert.That(response.TryGetProperty("x-error-codes", out var errorCodes), Is.True,
                    $"Operation '{opId}' response '{statusKey}' must declare 'x-error-codes'.");

                var actualTuples = errorCodes.EnumerateArray()
                    .Select(e => (
                        Code: e.GetProperty("code").GetString()!,
                        Location: e.GetProperty("location").GetString()!,
                        Source: e.GetProperty("source").GetString()!,
                        Conditions: e.GetProperty("conditions").GetString()!
                    ))
                    .ToList();

                var actualPairs = actualTuples.Select(t => (t.Code, t.Location)).ToHashSet();
                var expectedPairs = expectedTuples.Select(t => (t.Code, t.Location)).ToHashSet();

                Assert.Multiple(() =>
                {
                    Assert.That(actualPairs, Is.EquivalentTo(expectedPairs),
                        $"Operation '{opId}' status '{statusKey}' tuples (Code, Location) mismatch.");

                    // Source and conditions validation for each tuple
                    foreach (var expected in expectedTuples)
                    {
                        var actual = actualTuples.FirstOrDefault(t => t.Code == expected.Code && t.Location == expected.Location);
                        Assert.That(actual, Is.Not.EqualTo(default((string, string, string, string))),
                            $"Actual tuple '{expected.Code}' at location '{expected.Location}' not found in operation '{opId}' response '{statusKey}'.");

                        Assert.That(actual.Source, Is.EqualTo(expected.Source),
                            $"Source for '{actual.Code}' on '{opId}' status '{statusKey}' must be '{expected.Source}'.");

                        var expectedCondition = expected.OverrideConditions ?? authCodes[expected.Code].Conditions;
                        Assert.That(actual.Conditions, Is.Not.Null.And.Not.Empty,
                            $"Conditions for '{actual.Code}' on '{opId}' status '{statusKey}' must not be empty.");
                        Assert.That(actual.Conditions, Is.EqualTo(expectedCondition),
                            $"Conditions for '{actual.Code}' on '{opId}' status '{statusKey}' must match effective definition.");
                    }

                    // Validate x-applied-profiles
                    Assert.That(response.TryGetProperty("x-applied-profiles", out var profilesElem), Is.True,
                        $"Operation '{opId}' response '{statusKey}' must declare 'x-applied-profiles'.");

                    var actualAppliedProfiles = profilesElem.EnumerateArray()
                        .Select(p => p.GetString()!)
                        .ToList();

                    var expectedApplied = _expectedAppliedProfiles[opId].GetValueOrDefault(statusCode, []);
                    Assert.That(actualAppliedProfiles, Is.EquivalentTo(expectedApplied),
                        $"Operation '{opId}' status '{statusKey}' applied profiles mismatch.");
                });
            }
        }
    }

    [Test]
    public void AllOperationResponses_RenderedDescriptions_MustContainSemanticDetails()
    {
        using var doc = LoadDiskArtifact();
        var paths = doc.RootElement.GetProperty("paths");
        var authCodes = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        foreach (var (opId, expectedStatuses) in _independentExpectedOracle)
        {
            var spec = _expectedScopedOperations[opId];
            var operation = paths.GetProperty(spec.Path).GetProperty(spec.Method);
            var responses = operation.GetProperty("responses");

            foreach (var (statusCode, expectedTuples) in expectedStatuses)
            {
                var statusKey = statusCode.ToString(CultureInfo.InvariantCulture);
                var response = responses.GetProperty(statusKey);
                var desc = response.GetProperty("description").GetString();

                Assert.That(desc, Is.Not.Null.And.Not.Empty,
                    $"Operation '{opId}' response '{statusKey}' must have description.");

                Assert.That(response.TryGetProperty("x-error-codes", out var errorCodesElem), Is.True,
                    $"Operation '{opId}' response '{statusKey}' must declare 'x-error-codes'.");

                var actualTuples = errorCodesElem.EnumerateArray()
                    .Select(e => (
                        Code: e.GetProperty("code").GetString()!,
                        Location: e.GetProperty("location").GetString()!,
                        Conditions: e.GetProperty("conditions").GetString()!
                    ))
                    .ToList();

                var descLines = desc!.Split('\n', StringSplitOptions.TrimEntries);

                Assert.Multiple(() =>
                {
                    Assert.That(desc, Does.Contain("**Possible Error Codes:**"),
                        $"Operation '{opId}' response '{statusKey}' description must contain '**Possible Error Codes:**'.");

                    foreach (var (code, location, _, _) in expectedTuples)
                    {
                        var actualTuple = actualTuples.FirstOrDefault(t => t.Code == code && t.Location == location);
                        Assert.That(actualTuple, Is.Not.EqualTo(default((string, string, string))),
                            $"Tuple ({code}, {location}) not found in x-error-codes.");

                        var bulletPrefix = $"- `{code}` (location: `{location}`):";
                        var entryLine = descLines.FirstOrDefault(l => l.StartsWith(bulletPrefix, StringComparison.Ordinal));

                        Assert.That(entryLine, Is.Not.Null,
                            $"Operation '{opId}' response '{statusKey}' description must contain bullet line for '{code}' at location '{location}'.");

                        var authoritativeDesc = authCodes[code].Description;
                        Assert.That(entryLine, Does.Contain(authoritativeDesc),
                            $"Bullet line for '{code}' must contain authoritative description.");

                        if (!string.IsNullOrEmpty(actualTuple.Conditions))
                        {
                            Assert.That(entryLine, Does.Contain($"Conditions: {actualTuple.Conditions}"),
                                $"Bullet line for '{code}' must contain its effective conditions '{actualTuple.Conditions}'.");
                        }
                    }
                });
            }
        }
    }

    [Test]
    public void ProblemDetails_MustUseOpenStringTypes()
    {
        using var doc = LoadDiskArtifact();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.That(schemas.TryGetProperty("ProblemDetails", out var pdSchema), Is.True,
            "ProblemDetails schema must exist in components.schemas.");

        var props = pdSchema.GetProperty("properties");

        Assert.Multiple(() =>
        {
            // errorCode must exist and be an open string (no enum, no oneOf, no anyOf, no allOf)
            Assert.That(props.TryGetProperty("errorCode", out var errorCodeProp), Is.True,
                "ProblemDetails must declare 'errorCode' property.");
            Assert.That(errorCodeProp.GetProperty("type").GetString(), Is.EqualTo("string"),
                "errorCode.type must be 'string'.");
            Assert.That(errorCodeProp.TryGetProperty("enum", out _), Is.False,
                "errorCode must NOT have 'enum' (must be an open string).");
            Assert.That(errorCodeProp.TryGetProperty("oneOf", out _), Is.False,
                "errorCode must NOT have 'oneOf' (closed set prohibited by DoD).");
            Assert.That(errorCodeProp.TryGetProperty("anyOf", out _), Is.False,
                "errorCode must NOT have 'anyOf'.");
            Assert.That(errorCodeProp.TryGetProperty("allOf", out _), Is.False,
                "errorCode must NOT have 'allOf'.");

            // traceId must exist
            Assert.That(props.TryGetProperty("traceId", out var traceIdProp), Is.True,
                "ProblemDetails must declare 'traceId' property.");
            Assert.That(traceIdProp.GetProperty("type").GetString(), Is.EqualTo("string"),
                "traceId.type must be 'string'.");

            // validationErrors path must be mandatory and strictly asserted without conditional skips
            Assert.That(props.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True,
                "ProblemDetails must declare 'validationErrors' property.");
            Assert.That(validationErrorsProp.GetProperty("type").GetString(), Is.EqualTo("array"),
                "validationErrors.type must be 'array'.");

            Assert.That(validationErrorsProp.TryGetProperty("items", out var itemsProp), Is.True,
                "validationErrors must declare 'items' schema.");
            Assert.That(itemsProp.GetProperty("type").GetString(), Is.EqualTo("object"),
                "validationErrors.items.type must be 'object'.");

            Assert.That(itemsProp.TryGetProperty("properties", out var itemProps), Is.True,
                "validationErrors.items must declare 'properties'.");

            Assert.That(itemProps.TryGetProperty("field", out var fieldProp), Is.True,
                "validationErrors.items.properties must declare 'field'.");
            Assert.That(fieldProp.GetProperty("type").GetString(), Is.EqualTo("string"),
                "validationErrors.items.properties.field.type must be 'string'.");

            Assert.That(itemProps.TryGetProperty("code", out var codeProp), Is.True,
                "validationErrors.items.properties must declare 'code'.");
            Assert.That(codeProp.GetProperty("type").GetString(), Is.EqualTo("string"),
                "validationErrors.items.properties.code.type must be 'string'.");
            Assert.That(codeProp.TryGetProperty("enum", out _), Is.False,
                "validationErrors.items.properties.code must NOT have 'enum' (must be an open string).");
            Assert.That(codeProp.TryGetProperty("oneOf", out _), Is.False,
                "validationErrors.items.properties.code must NOT have 'oneOf' (closed set prohibited by DoD).");
            Assert.That(codeProp.TryGetProperty("anyOf", out _), Is.False,
                "validationErrors.items.properties.code must NOT have 'anyOf'.");
            Assert.That(codeProp.TryGetProperty("allOf", out _), Is.False,
                "validationErrors.items.properties.code must NOT have 'allOf'.");
        });
    }

    [Test]
    public void PlantRequestSchemas_DeclareRequiredFieldsAndConfirmedOpenTasksVersion()
    {
        using var doc = LoadDiskArtifact();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        var replace = schemas.GetProperty("ReplacePlantRequest");
        var changeStatus = schemas.GetProperty("ChangePlantStatusRequest");

        static List<string?> Required(JsonElement schema) =>
            schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToList();

        Assert.Multiple(() =>
        {
            // reason is required only while the old plant is active, which the domain checks (SPEC §11.4).
            Assert.That(Required(replace), Is.EquivalentTo(_expectedReplaceRequired));
            Assert.That(Required(changeStatus), Is.EquivalentTo(_expectedChangeStatusRequired));

            foreach (var schema in (JsonElement[])[replace, changeStatus])
            {
                var props = schema.GetProperty("properties");
                Assert.That(props.TryGetProperty("confirmedOpenTasksVersion", out _), Is.True);
                Assert.That(props.TryGetProperty("confirmedOpenTaskIds", out _), Is.False);
                Assert.That(props.TryGetProperty("confirmOpenTasks", out _), Is.False);
            }
        });
    }

    [Test]
    public void ZeroDanglingReferences_InEntireDocument()
    {
        using var doc = LoadDiskArtifact();
        var root = doc.RootElement;
        var schemas = root.GetProperty("components").GetProperty("schemas");
        var schemaNames = schemas.EnumerateObject().Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

        var refList = new List<string>();
        CollectRefs(root, refList);

        Assert.That(refList, Is.Not.Empty, "Document should contain schema references.");

        foreach (var r in refList)
        {
            Assert.That(r, Does.StartWith("#/components/schemas/"),
                $"Reference '{r}' should target #/components/schemas/");

            var targetName = r["#/components/schemas/".Length..];
            Assert.That(schemaNames, Does.Contain(targetName),
                $"Reference '{r}' targets non-existent schema '{targetName}' (dangling reference detected!).");
        }
    }

    private static void CollectRefs(JsonElement element, List<string> refList)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.NameEquals("$ref") && prop.Value.ValueKind == JsonValueKind.String)
                    {
                        refList.Add(prop.Value.GetString()!);
                    }
                    else
                    {
                        CollectRefs(prop.Value, refList);
                    }
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectRefs(item, refList);
                }
                break;
        }
    }

    [Test]
    public async Task PipelineDriftCheck_DiskArtifactMatchesInMemoryPipeline()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var inMemoryJson = await response.Content.ReadAsStringAsync();
        using var inMemoryDoc = JsonDocument.Parse(inMemoryJson);
        using var onDiskDoc = LoadDiskArtifact();

        var inMemoryRoot = inMemoryDoc.RootElement;
        var onDiskRoot = onDiskDoc.RootElement;

        // 1. Verify root properties & catalog metadata
        Assert.Multiple(() =>
        {
            Assert.That(onDiskRoot.GetProperty("openapi").GetString(),
                Is.EqualTo(inMemoryRoot.GetProperty("openapi").GetString()),
                "OpenAPI version must match between in-memory and on-disk.");

            Assert.That(inMemoryRoot.TryGetProperty("x-error-catalog", out var inMemCatalog), Is.True);
            Assert.That(onDiskRoot.TryGetProperty("x-error-catalog", out var onDiskCatalog), Is.True);

            Assert.That(onDiskCatalog.GetProperty("version").GetString(),
                Is.EqualTo(inMemCatalog.GetProperty("version").GetString()),
                "x-error-catalog.version mismatch between in-memory and on-disk.");

            // Full-fidelity code comparison: description, conditions, distinctions, defaultHttpStatus, defaultLocation
            var inMemCodes = inMemCatalog.GetProperty("codes");
            var onDiskCodes = onDiskCatalog.GetProperty("codes");

            var inMemCodeNames = inMemCodes.EnumerateObject().Select(c => c.Name).ToHashSet();
            var onDiskCodeNames = onDiskCodes.EnumerateObject().Select(c => c.Name).ToHashSet();
            Assert.That(onDiskCodeNames, Is.EquivalentTo(inMemCodeNames), "Catalog code names must match.");

            foreach (var codeName in inMemCodeNames)
            {
                var inMemCode = inMemCodes.GetProperty(codeName);
                var onDiskCode = onDiskCodes.GetProperty(codeName);

                Assert.That(onDiskCode.GetProperty("description").GetString(),
                    Is.EqualTo(inMemCode.GetProperty("description").GetString()),
                    $"Description for code '{codeName}' differs between in-memory and on-disk.");

                Assert.That(onDiskCode.GetProperty("conditions").GetString(),
                    Is.EqualTo(inMemCode.GetProperty("conditions").GetString()),
                    $"Conditions for code '{codeName}' differ between in-memory and on-disk.");

                Assert.That(onDiskCode.GetProperty("distinctions").GetString(),
                    Is.EqualTo(inMemCode.GetProperty("distinctions").GetString()),
                    $"Distinctions for code '{codeName}' differ between in-memory and on-disk.");

                Assert.That(onDiskCode.GetProperty("defaultHttpStatus").GetInt32(),
                    Is.EqualTo(inMemCode.GetProperty("defaultHttpStatus").GetInt32()),
                    $"DefaultHttpStatus for code '{codeName}' differs between in-memory and on-disk.");

                Assert.That(onDiskCode.GetProperty("defaultLocation").GetString(),
                    Is.EqualTo(inMemCode.GetProperty("defaultLocation").GetString()),
                    $"DefaultLocation for code '{codeName}' differs between in-memory and on-disk.");
            }

            // Full-fidelity profile comparison: name, description, httpStatus, codes array
            var inMemProfiles = inMemCatalog.GetProperty("profiles");
            var onDiskProfiles = onDiskCatalog.GetProperty("profiles");

            var inMemProfileNames = inMemProfiles.EnumerateObject().Select(p => p.Name).ToHashSet();
            var onDiskProfileNames = onDiskProfiles.EnumerateObject().Select(p => p.Name).ToHashSet();
            Assert.That(onDiskProfileNames, Is.EquivalentTo(inMemProfileNames), "Catalog profile names must match.");

            foreach (var profileName in inMemProfileNames)
            {
                var inMemProf = inMemProfiles.GetProperty(profileName);
                var onDiskProf = onDiskProfiles.GetProperty(profileName);

                Assert.That(onDiskProf.GetProperty("name").GetString(),
                    Is.EqualTo(inMemProf.GetProperty("name").GetString()),
                    $"Name for profile '{profileName}' differs between in-memory and on-disk.");

                Assert.That(onDiskProf.GetProperty("description").GetString(),
                    Is.EqualTo(inMemProf.GetProperty("description").GetString()),
                    $"Description for profile '{profileName}' differs between in-memory and on-disk.");

                var inMemHasHs = inMemProf.TryGetProperty("httpStatus", out var inMemHs) && inMemHs.ValueKind == JsonValueKind.Number;
                var onDiskHasHs = onDiskProf.TryGetProperty("httpStatus", out var onDiskHs) && onDiskHs.ValueKind == JsonValueKind.Number;
                Assert.That(onDiskHasHs, Is.EqualTo(inMemHasHs), $"Profile '{profileName}' httpStatus presence differs.");
                if (inMemHasHs)
                {
                    Assert.That(onDiskHs.GetInt32(), Is.EqualTo(inMemHs.GetInt32()),
                        $"Profile '{profileName}' httpStatus value differs.");
                }

                var inMemProfileCodes = inMemProf.GetProperty("codes").EnumerateArray()
                    .Select(c => (
                        Code: c.GetProperty("code").GetString()!,
                        Location: c.GetProperty("location").GetString()!,
                        DefaultHttpStatus: c.TryGetProperty("defaultHttpStatus", out var dhs) && dhs.ValueKind == JsonValueKind.Number ? dhs.GetInt32() : (int?)null
                    ))
                    .ToList();

                var onDiskProfileCodes = onDiskProf.GetProperty("codes").EnumerateArray()
                    .Select(c => (
                        Code: c.GetProperty("code").GetString()!,
                        Location: c.GetProperty("location").GetString()!,
                        DefaultHttpStatus: c.TryGetProperty("defaultHttpStatus", out var dhs) && dhs.ValueKind == JsonValueKind.Number ? dhs.GetInt32() : (int?)null
                    ))
                    .ToList();

                Assert.That(onDiskProfileCodes, Is.EquivalentTo(inMemProfileCodes),
                    $"Profile '{profileName}' codes array differs between in-memory and on-disk.");
            }
        });

        // 2. Verify all 11 operations responses, rendered descriptions, x-applied-profiles, and x-error-codes match
        var inMemPaths = inMemoryRoot.GetProperty("paths");
        var onDiskPaths = onDiskRoot.GetProperty("paths");

        foreach (var (opId, spec) in _expectedScopedOperations)
        {
            var inMemOp = inMemPaths.GetProperty(spec.Path).GetProperty(spec.Method);
            var onDiskOp = onDiskPaths.GetProperty(spec.Path).GetProperty(spec.Method);

            var inMemResponses = inMemOp.GetProperty("responses");
            var onDiskResponses = onDiskOp.GetProperty("responses");

            foreach (var statusKey in inMemResponses.EnumerateObject().Select(p => p.Name))
            {
                if (!int.TryParse(statusKey, out var statusCode) || statusCode < 400)
                {
                    continue;
                }

                Assert.That(onDiskResponses.TryGetProperty(statusKey, out var onDiskResp), Is.True,
                    $"On-disk document missing status '{statusKey}' for operation '{opId}'.");

                var inMemResp = inMemResponses.GetProperty(statusKey);

                Assert.Multiple(() =>
                {
                    // Compare rendered markdown description
                    var inMemDesc = inMemResp.GetProperty("description").GetString();
                    var onDiskDesc = onDiskResp.GetProperty("description").GetString();
                    Assert.That(onDiskDesc, Is.EqualTo(inMemDesc),
                        $"Rendered description for '{opId}' status '{statusKey}' differs between in-memory and on-disk.");

                    // Compare x-applied-profiles
                    var inMemHasProfiles = inMemResp.TryGetProperty("x-applied-profiles", out var inMemProfilesElem);
                    var onDiskHasProfiles = onDiskResp.TryGetProperty("x-applied-profiles", out var onDiskProfilesElem);
                    Assert.That(onDiskHasProfiles, Is.EqualTo(inMemHasProfiles),
                        $"Presence of x-applied-profiles for '{opId}' status '{statusKey}' differs.");

                    if (inMemHasProfiles)
                    {
                        var inMemApplied = inMemProfilesElem.EnumerateArray().Select(p => p.GetString()!).ToList();
                        var onDiskApplied = onDiskProfilesElem.EnumerateArray().Select(p => p.GetString()!).ToList();
                        Assert.That(onDiskApplied, Is.EquivalentTo(inMemApplied),
                            $"x-applied-profiles for '{opId}' status '{statusKey}' differs between in-memory and on-disk.");
                    }

                    // Compare x-error-codes tuples with source and conditions
                    if (inMemResp.TryGetProperty("x-error-codes", out var inMemCodes))
                    {
                        Assert.That(onDiskResp.TryGetProperty("x-error-codes", out var onDiskCodes), Is.True,
                            $"On-disk response '{statusKey}' for '{opId}' missing 'x-error-codes'.");

                        var inMemTuples = inMemCodes.EnumerateArray()
                            .Select(e => (
                                Code: e.GetProperty("code").GetString()!,
                                Location: e.GetProperty("location").GetString()!,
                                Source: e.GetProperty("source").GetString()!,
                                Conditions: e.GetProperty("conditions").GetString()!
                            ))
                            .ToList();

                        var onDiskTuples = onDiskCodes.EnumerateArray()
                            .Select(e => (
                                Code: e.GetProperty("code").GetString()!,
                                Location: e.GetProperty("location").GetString()!,
                                Source: e.GetProperty("source").GetString()!,
                                Conditions: e.GetProperty("conditions").GetString()!
                            ))
                            .ToList();

                        Assert.That(onDiskTuples, Is.EquivalentTo(inMemTuples),
                            $"Tuples (code, location, source, conditions) for '{opId}' status '{statusKey}' differ between in-memory and on-disk.");
                    }
                });
            }
        }

        // 3. Verify ProblemDetails schema drift
        var inMemPd = inMemoryRoot.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails");
        var onDiskPd = onDiskRoot.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails");

        Assert.Multiple(() =>
        {
            var inMemEc = inMemPd.GetProperty("properties").GetProperty("errorCode");
            var onDiskEc = onDiskPd.GetProperty("properties").GetProperty("errorCode");
            Assert.That(onDiskEc.GetProperty("type").GetString(), Is.EqualTo(inMemEc.GetProperty("type").GetString()));
            Assert.That(onDiskEc.TryGetProperty("enum", out _), Is.EqualTo(inMemEc.TryGetProperty("enum", out _)));
            Assert.That(onDiskEc.TryGetProperty("oneOf", out _), Is.EqualTo(inMemEc.TryGetProperty("oneOf", out _)));
            Assert.That(onDiskEc.TryGetProperty("anyOf", out _), Is.EqualTo(inMemEc.TryGetProperty("anyOf", out _)));
            Assert.That(onDiskEc.TryGetProperty("allOf", out _), Is.EqualTo(inMemEc.TryGetProperty("allOf", out _)));

            var inMemVe = inMemPd.GetProperty("properties").GetProperty("validationErrors").GetProperty("items").GetProperty("properties").GetProperty("code");
            var onDiskVe = onDiskPd.GetProperty("properties").GetProperty("validationErrors").GetProperty("items").GetProperty("properties").GetProperty("code");
            Assert.That(onDiskVe.GetProperty("type").GetString(), Is.EqualTo(inMemVe.GetProperty("type").GetString()));
            Assert.That(onDiskVe.TryGetProperty("enum", out _), Is.EqualTo(inMemVe.TryGetProperty("enum", out _)));
            Assert.That(onDiskVe.TryGetProperty("oneOf", out _), Is.EqualTo(inMemVe.TryGetProperty("oneOf", out _)));
            Assert.That(onDiskVe.TryGetProperty("anyOf", out _), Is.EqualTo(inMemVe.TryGetProperty("anyOf", out _)));
            Assert.That(onDiskVe.TryGetProperty("allOf", out _), Is.EqualTo(inMemVe.TryGetProperty("allOf", out _)));
        });
    }
}
