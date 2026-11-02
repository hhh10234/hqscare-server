using System.Globalization;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Api.OpenApi;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiErrorMappingIntegrityTests
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly string[] _expectedContentNegotiationProfile = ["common-content-negotiation"];

    private static readonly IReadOnlyList<ControllerActionDescriptor> _discoveredActionDescriptors = DiscoverControllerActionDescriptors();

    private static List<ControllerActionDescriptor> DiscoverControllerActionDescriptors()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore()
            .AddApplicationPart(typeof(HQSCare.Api.AssemblyMarker).Assembly);

        using var sp = services.BuildServiceProvider();
        var provider = sp.GetRequiredService<IActionDescriptorCollectionProvider>();

        return provider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(cad => typeof(ApiControllerBase).IsAssignableFrom(cad.ControllerTypeInfo.AsType()))
            .ToList();
    }

    private static readonly Dictionary<string, ExpectedOperationSpec> _authoritativeExpectedErrorMatrix = new()
    {
        ["Users_CreateOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.CreateOrchardOwnerAsync),
            OperationId = "Users_CreateOrchardOwner",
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
                    ("User.Username.Required", "validationErrorItem"),
                    ("User.Username.TooShort", "validationErrorItem"),
                    ("User.Username.TooLong", "validationErrorItem"),
                    ("User.Username.InvalidFormat", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.Password.Required", "validationErrorItem"),
                    ("User.Password.TooShort", "validationErrorItem"),
                    ("User.Password.MissingUppercase", "validationErrorItem"),
                    ("User.Password.MissingLowercase", "validationErrorItem"),
                    ("User.Password.MissingDigit", "validationErrorItem"),
                    ("User.Password.MissingSpecialChar", "validationErrorItem"),
                    ("User.OrchardId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("MemberOrchard.AlreadyHasOwner", "errorCode"),
                    ("User.UsernameAlreadyExists", "errorCode"),
                    ("User.EmailAlreadyExists", "errorCode")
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
                    ("User.Username.Required", "validationErrorItem"),
                    ("User.Username.TooShort", "validationErrorItem"),
                    ("User.Username.TooLong", "validationErrorItem"),
                    ("User.Username.InvalidFormat", "validationErrorItem"),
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
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem")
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
        ["Users_GetUsers"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetUsersAsync),
            OperationId = "Users_GetUsers",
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
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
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
        ["Users_GetUserById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetUserByIdAsync),
            OperationId = "Users_GetUserById",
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
        ["Users_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.UpdateStatusAsync),
            OperationId = "Users_UpdateStatus",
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
                    ("User.CannotDeactivateSelf", "both")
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
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Users_DeleteUser"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.DeleteUserAsync),
            OperationId = "Users_DeleteUser",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.CannotDeleteSelf", "both")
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
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["Orchards_GetBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetBoundaryAsync),
            OperationId = "Orchards_GetBoundary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_ConfigureBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.ConfigureBoundaryAsync),
            OperationId = "Orchards_ConfigureBoundary",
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
                    ("MemberOrchard.Boundary.Required", "validationErrorItem"),
                    ("MemberOrchard.Boundary.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("MemberOrchard.ZonesOutsideCorrectedBoundary", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.BoundaryRequiresActiveOrchard", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_GetZones"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZonesAsync),
            OperationId = "Orchards_GetZones",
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
                    ("Zone.OrchardId.Required", "validationErrorItem"),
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
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_GetZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZoneAsync),
            OperationId = "Orchards_GetZone",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_CreateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.CreateZoneAsync),
            OperationId = "Orchards_CreateZone",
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
                    ("Zone.ZoneCode.Required", "validationErrorItem"),
                    ("Zone.ZoneCode.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.ZoneCodeAlreadyExists", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_UpdateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.UpdateZoneAsync),
            OperationId = "Orchards_UpdateZone",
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
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode"),
                    ("Zone.DoesNotContainAllPlantingRows", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_DeleteZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.DeleteZoneAsync),
            OperationId = "Orchards_DeleteZone",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.CannotDeleteWithRows", "errorCode"),
                    ("Zone.CannotDeleteWithHistory", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["Plants_ChangeStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ChangeStatusAsync),
            OperationId = "Plants_ChangeStatus",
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
                    ("Plant.Id.Required", "validationErrorItem"),
                    ("Plant.NewStatus.Required", "validationErrorItem"),
                    ("Plant.NewStatus.InvalidValue", "validationErrorItem"),
                    ("Plant.EffectiveDate.Required", "validationErrorItem"),
                    ("Plant.Reason.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.StatusEffectiveDateInFuture", "both")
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
                    ("Plant.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Plant.CannotChangeTerminalPlant", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Plants_Replace"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ReplaceAsync),
            OperationId = "Plants_Replace",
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
                    ("Plant.PlantPositionId.Required", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.PlantingDateInFuture", "both"),
                    ("Plant.StatusReasonRequired", "both"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both")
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
                    ("PlantPosition.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Plant.NoPlantToReplace", "errorCode"),
                    ("Plant.CurrentPlantChanged", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["OrchardMap_GetMap"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.GetMapAsync),
            OperationId = "OrchardMap_GetMap",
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
                    ("OrchardMap.Layers.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.OutOfRange", "validationErrorItem")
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
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },
        ["OrchardMap_Search"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.SearchAsync),
            OperationId = "OrchardMap_Search",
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
                    ("OrchardMap.SearchTerm.Required", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("OrchardMap.LifecycleStatuses.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.ObjectTypes.InvalidValue", "validationErrorItem")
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
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },
        ["Plants_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetByIdAsync),
            OperationId = "Plants_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.Id.Required", "validationErrorItem")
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
                    ("Plant.NotFound", "errorCode")
                ]
            }
        },
        ["Plants_GetPositionHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetPositionHistoryAsync),
            OperationId = "Plants_GetPositionHistory",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.PlantPositionId.Required", "validationErrorItem")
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
                    ("PlantPosition.NotFound", "errorCode")
                ]
            }
        }
    };

    [Test]
    public void All11Operations_MustBeMapped()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        Assert.That(registry.Mappings, Has.Count.EqualTo(26), "Registry must contain exactly 26 mapped operations.");

        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName);
            Assert.That(mapping, Is.Not.Null, $"Mapping for operation '{opId}' must be registered.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for action '{spec.ActionMethodName}'.");
        }
    }

    [Test]
    public void ActionLinkage_AllControllerActions_MustMatchRegistryAndOracleBidirectionally()
    {
        var discoveredActions = _discoveredActionDescriptors;

        Assert.That(discoveredActions, Has.Count.EqualTo(26),
            "Exactly 26 API controller actions must be discovered via MVC application model.");

        var registry = OpenApiErrorMappingRegistry.Instance;

        // 1. Every discovered controller action descriptor must be registered with exact matching ExpectedOperationId
        foreach (var cad in discoveredActions)
        {
            var controllerType = cad.ControllerTypeInfo.AsType();
            var method = cad.MethodInfo;
            var computedOpId = $"{cad.ControllerName}_{cad.ActionName}";

            var mapping = registry.FindMapping(controllerType, method.Name);
            Assert.That(mapping, Is.Not.Null,
                $"Missing registry mapping for controller action '{controllerType.Name}.{method.Name}'.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(computedOpId),
                $"OperationId mismatch for '{controllerType.Name}.{method.Name}'. Computed '{computedOpId}', registry has '{mapping.ExpectedOperationId}'.");
            Assert.That(mapping.ExpectedOperationId, Is.EqualTo($"{cad.ControllerName}_{cad.ActionName}"),
                $"ControllerActionDescriptor naming mismatch for '{controllerType.Name}.{method.Name}'.");
        }

        // 2. Bidirectional: no orphan mappings in registry without a discovered controller action descriptor
        foreach (var ((controllerType, actionMethodName), mapping) in registry.Mappings)
        {
            var match = discoveredActions.FirstOrDefault(cad =>
                cad.ControllerTypeInfo.AsType() == controllerType && cad.MethodInfo.Name == actionMethodName);
            Assert.That(match, Is.Not.Null,
                $"Orphan mapping in registry: '{controllerType.Name}.{actionMethodName}' has no matching MVC controller action descriptor.");
        }
    }

    [Test]
    public void EffectiveMapping_MustMatchAuthoritativeOracle()
    {
        VerifyRegistryAgainstOracle(OpenApiErrorMappingRegistry.Instance.Mappings, _authoritativeExpectedErrorMatrix);
    }

    [Test]
    public void All7RequestBodyOperations_MustHave415AndContentNegotiationProfile()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        var bodyOps = _authoritativeExpectedErrorMatrix
            .Where(x => x.Value.HasRequestBody)
            .ToList();

        Assert.That(bodyOps, Has.Count.EqualTo(14), "Exactly 14 operations must have a request body.");

        foreach (var (opId, spec) in bodyOps)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName)!;
            Assert.That(mapping.AppliedProfiles, Does.Contain("common-content-negotiation"),
                $"Body operation '{opId}' must include 'common-content-negotiation' profile.");

            Assert.That(spec.StatusErrors.ContainsKey(415), Is.True,
                $"Body operation '{opId}' must declare status 415 in authoritative oracle.");
        }
    }

    [Test]
    public void TransformerOutput_MustSynthesize415AndInjectExtensions()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Auth_Login",
            RequestBody = new OpenApiRequestBody()
        };

        OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

        // 1. Verify 415 response synthesis with ProblemDetails schema
        Assert.That(operation.Responses, Is.Not.Null, "Operation Responses must not be null.");
        Assert.That(operation.Responses!.ContainsKey("415"), Is.True, "Transformer must synthesize status 415 for request body operations.");
        var response415 = (OpenApiResponse)operation.Responses["415"];
        Assert.That(response415.Content, Is.Not.Null, "Response 415 Content must not be null.");
        Assert.That(response415.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType415), Is.True,
            "Response 415 must contain application/problem+json media type.");
        Assert.That(mediaType415!.Schema, Is.Not.Null);
        Assert.That(mediaType415.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType415.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        // Verify 415 Markdown description matches transformer contract (default status description + Possible Error Codes + conditions)
        Assert.That(response415.Description, Does.StartWith("Unsupported Media Type. Request body content type not supported."));
        Assert.That(response415.Description, Does.Contain("**Possible Error Codes:**"));
        Assert.That(response415.Description, Does.Contain("- `Common.UnsupportedMediaType` (location: `errorCode`): Request Content-Type is not supported by the endpoint."));
        Assert.That(response415.Description, Does.Contain("Conditions: Request payload Content-Type is missing or not supported (e.g. non-JSON body sent to JSON endpoint)."));

        // Verify 415 extensions
        Assert.That(response415.Extensions, Is.Not.Null);
        Assert.That(response415.Extensions!.TryGetValue("x-error-codes", out var extCodes415), Is.True);
        Assert.That(response415.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles415), Is.True);

        var codesNode415 = ((JsonNodeExtension)extCodes415!).Node;
        var serializedCodes415 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes415, Has.Count.EqualTo(1));
        Assert.That(serializedCodes415[0].Code, Is.EqualTo("Common.UnsupportedMediaType"));
        Assert.That(serializedCodes415[0].Location, Is.EqualTo("errorCode"));
        Assert.That(serializedCodes415[0].Source, Is.EqualTo("profile"));

        var profilesNode415 = ((JsonNodeExtension)extProfiles415!).Node;
        var serializedProfiles415 = JsonSerializer.Deserialize<List<string>>(profilesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles415, Is.EquivalentTo(_expectedContentNegotiationProfile));

        // 2. Verify 400 response has extensions and error codes
        Assert.That(operation.Responses!.ContainsKey("400"), Is.True);
        var response400 = (OpenApiResponse)operation.Responses["400"];
        Assert.That(response400.Content, Is.Not.Null, "Response 400 Content must not be null.");
        Assert.That(response400.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType400), Is.True);
        Assert.That(mediaType400!.Schema, Is.Not.Null);
        Assert.That(mediaType400.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType400.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        Assert.That(response400.Description, Does.StartWith("Bad Request. Request validation or model binding failed."));
        Assert.That(response400.Description, Does.Contain("**Possible Error Codes:**"));

        // Verify deterministic LF newline formatting without carriage return
        Assert.That(response415.Description, Does.Not.Contain("\r"), "Response 415 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response400.Description, Does.Not.Contain("\r"), "Response 400 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response415.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 415 Description must format sections with LF line endings.");
        Assert.That(response400.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 400 Description must format sections with LF line endings.");

        Assert.That(response400.Extensions, Is.Not.Null);
        Assert.That(response400.Extensions!.ContainsKey("x-error-codes"), Is.True);
        Assert.That(response400.Extensions!.ContainsKey("x-applied-profiles"), Is.True);

        var codesNode400 = ((JsonNodeExtension)response400.Extensions!["x-error-codes"]!).Node;
        var serializedCodes400 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes400.Any(c => c.Code == UserValidationCodes.UsernameRequired), Is.True);

        var profilesNode400 = ((JsonNodeExtension)response400.Extensions!["x-applied-profiles"]!).Node;
        var serializedProfiles400 = JsonSerializer.Deserialize<List<string>>(profilesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles400, Does.Contain("common-model-binding-body"));
        Assert.That(serializedProfiles400, Does.Contain("common-validation-behaviour"));
    }

    [Test]
    public void TransformerOutput_AllRenderedDescriptions_MustUseDeterministicLfNewline_AcrossPlatforms()
    {
        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var cad = _discoveredActionDescriptors.First(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId,
                RequestBody = spec.HasRequestBody ? new OpenApiRequestBody() : null
            };

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

            Assert.That(operation.Responses, Is.Not.Null, $"Responses for operation '{opId}' must not be null.");
            foreach (var (statusCode, resp) in operation.Responses!)
            {
                if (resp is OpenApiResponse apiResponse && !string.IsNullOrEmpty(apiResponse.Description))
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(apiResponse.Description, Does.Not.Contain("\r"),
                            $"Operation '{opId}' status '{statusCode}' description must use strictly LF newline without carriage return.");

                        if (apiResponse.Description.Contains("**Possible Error Codes:**", StringComparison.Ordinal))
                        {
                            Assert.That(apiResponse.Description, Does.Contain("\n\n**Possible Error Codes:**\n"),
                                $"Operation '{opId}' status '{statusCode}' description must separate header with LF newlines.");
                        }
                    });
                }
            }
        }
    }

    [Test]
    public void TransformerOutput_WhenOperationIdNullOrEmpty_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var opNull = new OpenApiOperation { OperationId = null };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opNull, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is null.");

        var opEmpty = new OpenApiOperation { OperationId = string.Empty };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opEmpty, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is empty.");
    }

    [Test]
    public void TransformerOutput_WhenOperationIdMismatched_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Wrong_OperationId"
        };

        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId does not match registry.");
    }

    [Test]
    public void TransformerOutput_WhenActionNameMismatched_MustThrow()
    {
        var realCad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var cad = new ControllerActionDescriptor
        {
            ControllerTypeInfo = realCad.ControllerTypeInfo,
            ControllerName = realCad.ControllerName,
            ActionName = "DifferentActionName",
            MethodInfo = realCad.MethodInfo
        };

        var operation = new OpenApiOperation { OperationId = "Auth_Login" };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when ControllerActionDescriptor.ActionName does not match registry.");
    }

    // Bidirectional Verification Gate (R1 & F3)
    internal static void VerifyRegistryAgainstOracle(
        IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> actualMappings,
        Dictionary<string, ExpectedOperationSpec> expectedMatrix)
    {
        var profiles = OpenApiCommonProfiles.GetProfiles();

        // 1. Check operation count and bidirectional existence
        Assert.That(actualMappings, Has.Count.EqualTo(expectedMatrix.Count),
            $"Operation count mismatch. Expected {expectedMatrix.Count}, got {actualMappings.Count}.");

        var actualOpIds = actualMappings.Values.Select(m => m.ExpectedOperationId).ToList();
        var expectedOpIds = expectedMatrix.Keys.ToList();
        Assert.That(actualOpIds, Is.EquivalentTo(expectedOpIds),
            "ExpectedOperationId set in registry does not match authoritative oracle.");

        foreach (var (opId, spec) in expectedMatrix)
        {
            Assert.That(actualMappings.TryGetValue((spec.ControllerType, spec.ActionMethodName), out var mapping), Is.True,
                $"Mapping for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}) must be present.");

            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for '{opId}'. Expected '{spec.OperationId}', got '{mapping.ExpectedOperationId}'.");

            // 2. Exact profile set equivalence (two-way: no missing, no extra)
            Assert.That(mapping.AppliedProfiles, Is.EquivalentTo(spec.Profiles),
                $"Profiles for operation '{opId}' mismatch.");

            // 3. Exact status codes equivalence (two-way: no missing, no extra)
            var actualStatuses = mapping.ExplicitErrors.Select(e => e.StatusCode)
                .Concat(mapping.AppliedProfiles
                    .Where(profiles.ContainsKey)
                    .Select(p => profiles[p].HttpStatus)
                    .Where(s => s.HasValue)
                    .Select(s => s!.Value))
                .Distinct()
                .ToList();

            var expectedStatuses = spec.StatusErrors.Keys.ToList();
            Assert.That(actualStatuses, Is.EquivalentTo(expectedStatuses),
                $"Status codes for operation '{opId}' mismatch.");

            // 4. Exact (Code, Location) pairs equivalence per status (two-way: no missing, no extra)
            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var effectiveActual = ResolveEffectiveErrors(mapping, profiles, statusCode);
                Assert.That(effectiveActual, Is.EquivalentTo(expectedErrors),
                    $"Operation '{opId}' status {statusCode} (Code, Location) tuples mismatch in registry.");
            }

            // 5. Direct Transformer Output Verification (Two-way check on actual serialized extensions & responses)
            var cad = _discoveredActionDescriptors.FirstOrDefault(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);
            Assert.That(cad, Is.Not.Null,
                $"Missing MVC controller action descriptor for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}).");

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId
            };
            if (spec.HasRequestBody)
            {
                operation.RequestBody = new OpenApiRequestBody();
            }

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null, explicitMapping: mapping);

            // Verify transformer output status codes match expected statuses
            Assert.That(operation.Responses, Is.Not.Null,
                $"Transformer output missing Responses for operation '{opId}'.");
            var outputStatuses = operation.Responses!.Keys
                .Where(k => int.TryParse(k, out _))
                .Select(int.Parse)
                .ToList();

            Assert.That(outputStatuses, Is.EquivalentTo(expectedStatuses),
                $"Transformer output status codes for operation '{opId}' mismatch.");

            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var statusKey = statusCode.ToString(CultureInfo.InvariantCulture);
                Assert.That(operation.Responses!.TryGetValue(statusKey, out var respBase), Is.True,
                    $"Transformer output missing response {statusCode} for operation '{opId}'.");

                var resp = (OpenApiResponse)respBase!;
                Assert.That(resp.Extensions, Is.Not.Null,
                    $"Transformer output response {statusCode} for operation '{opId}' missing extensions.");

                // Verify output x-error-codes tuples
                Assert.That(resp.Extensions!.TryGetValue("x-error-codes", out var extCodes), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-error-codes.");
                var codesNode = ((JsonNodeExtension)extCodes!).Node;
                var outputCodeItems = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode!.ToJsonString(), _serializerOptions)!;
                var outputTuples = outputCodeItems.Select(c => (c.Code, c.Location)).ToList();
                Assert.That(outputTuples, Is.EquivalentTo(expectedErrors),
                    $"Transformer output x-error-codes tuples for operation '{opId}' status {statusCode} mismatch.");

                // Verify output x-applied-profiles
                Assert.That(resp.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-applied-profiles.");
                var profilesNode = ((JsonNodeExtension)extProfiles!).Node;
                var outputProfiles = JsonSerializer.Deserialize<List<string>>(profilesNode!.ToJsonString(), _serializerOptions)!;
                var expectedProfilesForStatus = spec.Profiles
                    .Where(pName => profiles.TryGetValue(pName, out var p) && (p.HttpStatus == statusCode || p.Codes.Any(c => c.DefaultHttpStatus == statusCode)))
                    .Distinct()
                    .ToList();
                Assert.That(outputProfiles, Is.EquivalentTo(expectedProfilesForStatus),
                    $"Transformer output x-applied-profiles for operation '{opId}' status {statusCode} mismatch.");
            }
        }
    }

    // Negative Fixtures for Gate Sensitivity (plan lines 563-566) - all invoking the shared bidirectional gate
    [Test]
    public void GateSensitivity_WhenMappingMissingCode_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: omit UserValidationCodes.UsernameRequired ("User.Username.Required") from Auth_Login 400
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.UsernameRequired)
            {
                continue;
            }
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Username.Required is missing from Auth_Login status 400.");
    }

    [Test]
    public void GateSensitivity_WhenStatusCodeWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var def = new OperationMappingDefinition(typeof(AccountController), nameof(AccountController.GetMyProfileAsync), "Account_GetMyProfile");
        def.ApplyProfile("common-auth-challenge");
        // Mutate: Corrupt status code: User.NotFound under 400 instead of 404 on Account_GetMyProfile (plan line 564)
        def.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, string.Empty);
        mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an error code is mapped to the wrong status code.");
    }

    [Test]
    public void GateSensitivity_WhenLocationWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: change location of User.Password.Required from ValidationErrorItem to ErrorCode (plan line 565)
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.PasswordRequired)
            {
                def.AddOperationError(err.StatusCode, err.Code, ErrorPayloadLocation.ErrorCode, err.Conditions);
            }
            else
            {
                def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Password.Required has the wrong payload location.");
    }

    [Test]
    public void GateSensitivity_WhenProfileMissing_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginMapping = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginMapping.ControllerType, loginMapping.ActionMethodName, loginMapping.ExpectedOperationId);
        // Mutate: Omit common-content-negotiation profile from Auth_Login 415
        def.ApplyProfile("common-model-binding-body");
        def.ApplyProfile("common-validation-behaviour");
        def.ApplyProfile("common-rate-limiting");
        def.ApplyProfile("common-uow-concurrency");
        foreach (var err in loginMapping.ExplicitErrors)
        {
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when common-content-negotiation profile is omitted from Auth_Login.");
    }

    [Test]
    public void GateSensitivity_WhenExtraProfileAdded_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var profileMapping = mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))];
        profileMapping.ApplyProfile("common-rate-limiting"); // Extra unexpected profile!

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an unexpected profile is added.");
    }

    private static List<(string Code, string Location)> ResolveEffectiveErrors(
        OperationMappingDefinition mapping,
        Dictionary<string, ErrorCatalogProfileEntry> profiles,
        int statusCode)
    {
        var candidateCodes = new Dictionary<(string Code, string Location), (string Code, string Location)>();

        foreach (var pName in mapping.AppliedProfiles)
        {
            if (profiles.TryGetValue(pName, out var p))
            {
                var profileMatchesStatus = p.HttpStatus == statusCode;
                foreach (var c in p.Codes)
                {
                    if (profileMatchesStatus || c.DefaultHttpStatus == statusCode)
                    {
                        candidateCodes[(c.Code, c.Location)] = (c.Code, c.Location);
                    }
                }
            }
        }

        foreach (var err in mapping.ExplicitErrors)
        {
            if (err.StatusCode == statusCode)
            {
                var loc = OpenApiErrorCatalogDiscovery.FormatLocation(err.Location);
                candidateCodes[(err.Code, loc)] = (err.Code, loc);
            }
        }

        return candidateCodes.Values
            .OrderBy(x => x.Code, StringComparer.Ordinal)
            .ThenBy(x => x.Location, StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<(Type, string), OperationMappingDefinition> CloneRegistry(OpenApiErrorMappingRegistry registry)
    {
        var copy = new Dictionary<(Type, string), OperationMappingDefinition>();
        foreach (var (k, v) in registry.Mappings)
        {
            var clone = new OperationMappingDefinition(v.ControllerType, v.ActionMethodName, v.ExpectedOperationId);
            foreach (var p in v.AppliedProfiles)
            {
                clone.ApplyProfile(p);
            }
            foreach (var err in v.ExplicitErrors)
            {
                clone.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
            copy[k] = clone;
        }
        return copy;
    }

    internal sealed class ExpectedOperationSpec
    {
        public required Type ControllerType { get; init; }
        public required string ActionMethodName { get; init; }
        public required string OperationId { get; init; }
        public required bool HasRequestBody { get; init; }
        public required List<string> Profiles { get; init; }
        public required Dictionary<int, List<(string Code, string Location)>> StatusErrors { get; init; }
    }
}
