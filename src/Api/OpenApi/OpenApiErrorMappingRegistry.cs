using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed class OpenApiErrorMappingRegistry
{
    private static readonly Lazy<OpenApiErrorMappingRegistry> InstanceHolder =
        new(() => new OpenApiErrorMappingRegistry());

    public static OpenApiErrorMappingRegistry Instance => InstanceHolder.Value;

    private readonly Dictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> _mappings = new();

    public IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> Mappings => _mappings;

    private OpenApiErrorMappingRegistry()
    {
        RegisterAll();
    }

    private void RegisterAll()
    {
        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetPagedAsync),
            expectedOperationId: "MemberOrchards_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    MemberOrchardValidationCodes.StatusInvalidValue);
            });

        ForAction<UnitsController>(
            nameof(UnitsController.GetPagedAsync),
            expectedOperationId: "Units_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    UnitValidationCodes.StatusInvalidValue);

            });

        ForAction<UnitsController>(
            nameof(UnitsController.GetByIdAsync),
            expectedOperationId: "Units_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");

            });

        ForAction<UnitsController>(
            nameof(UnitsController.CreateAsync),
            expectedOperationId: "Units_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.CodeRequired,
                    UnitValidationCodes.CodeTooLong,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<UnitsController>(
            nameof(UnitsController.UpdateAsync),
            expectedOperationId: "Units_Update",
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
                    UnitValidationCodes.IdRequired,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong,
                    UnitValidationCodes.RowVersionRequired,
                    UnitValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<UnitsController>(
            nameof(UnitsController.UpdateStatusAsync),
            expectedOperationId: "Units_UpdateStatus",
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
                    UnitValidationCodes.IdRequired,
                    UnitValidationCodes.IsActiveRequired,
                    UnitValidationCodes.RowVersionRequired,
                    UnitValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.GetPagedAsync),
            expectedOperationId: "Varieties_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    VarietyValidationCodes.StatusInvalidValue,
                    VarietyValidationCodes.FruitTypeIdRequired);

            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.GetByIdAsync),
            expectedOperationId: "Varieties_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");

            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.CreateAsync),
            expectedOperationId: "Varieties_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.FruitTypeIdRequired,
                    VarietyValidationCodes.CodeRequired,
                    VarietyValidationCodes.CodeTooLong,
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.UpdateAsync),
            expectedOperationId: "Varieties_Update",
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
                    VarietyValidationCodes.IdRequired,
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.DescriptionTooLong,
                    VarietyValidationCodes.RowVersionRequired,
                    VarietyValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.UpdateStatusAsync),
            expectedOperationId: "Varieties_UpdateStatus",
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
                    VarietyValidationCodes.IdRequired,
                    VarietyValidationCodes.IsActiveRequired,
                    VarietyValidationCodes.RowVersionRequired,
                    VarietyValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.GetPagedAsync),
            expectedOperationId: "FruitTypes_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    FruitTypeValidationCodes.StatusInvalidValue);

            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.GetByIdAsync),
            expectedOperationId: "FruitTypes_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");

            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.CreateAsync),
            expectedOperationId: "FruitTypes_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.CodeRequired,
                    FruitTypeValidationCodes.CodeTooLong,
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.UpdateAsync),
            expectedOperationId: "FruitTypes_Update",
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
                    FruitTypeValidationCodes.IdRequired,
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.DescriptionTooLong,
                    FruitTypeValidationCodes.RowVersionRequired,
                    FruitTypeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.UpdateStatusAsync),
            expectedOperationId: "FruitTypes_UpdateStatus",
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
                    FruitTypeValidationCodes.IdRequired,
                    FruitTypeValidationCodes.IsActiveRequired,
                    FruitTypeValidationCodes.RowVersionRequired,
                    FruitTypeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetMemberOrchardByIdAsync),
            expectedOperationId: "MemberOrchards_GetMemberOrchardById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.UpdateInformationAsync),
            expectedOperationId: "MemberOrchards_UpdateInformation",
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
                    MemberOrchardValidationCodes.IdRequired,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.OrchardNameRequired,
                    MemberOrchardValidationCodes.OrchardNameTooLong,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.UpdateStatusAsync),
            expectedOperationId: "MemberOrchards_UpdateStatus",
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
                    MemberOrchardValidationCodes.IdRequired,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.IsActiveRequired,
                    MemberOrchardValidationCodes.ReasonRequired,
                    MemberOrchardValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.ReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Deactivation requires a non-empty reason.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested orchard status is already set.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested orchard status is already set.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.RegisterMemberOrchardAsync),
            expectedOperationId: "MemberOrchards_RegisterMemberOrchard",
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
                    MemberOrchardValidationCodes.OrchardCodeRequired,
                    MemberOrchardValidationCodes.OrchardCodeTooLong,
                    MemberOrchardValidationCodes.OrchardNameRequired,
                    MemberOrchardValidationCodes.OrchardNameTooLong,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The normalized orchard code is already in use.");
            });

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
                mapping.ApplyProfile("common-uow-concurrency");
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
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.PasswordRequired,
                    UserValidationCodes.PasswordTooShort,
                    UserValidationCodes.PasswordMissingUppercase,
                    UserValidationCodes.PasswordMissingLowercase,
                    UserValidationCodes.PasswordMissingDigit,
                    UserValidationCodes.PasswordMissingSpecialChar,
                    UserValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.AlreadyHasOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard already has an assigned owner.");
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
                    UserValidationCodes.UsernameRequired,
                    UserValidationCodes.UsernameTooShort,
                    UserValidationCodes.UsernameTooLong,
                    UserValidationCodes.UsernameInvalidFormat,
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
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user profile to update was not found in the database.");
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

        // 8. Users_GetUsers
        ForAction<UsersController>(
            nameof(UsersController.GetUsersAsync),
            expectedOperationId: "Users_GetUsers",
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
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong);
            });

        // 9. Users_GetUserById
        ForAction<UsersController>(
            nameof(UsersController.GetUserByIdAsync),
            expectedOperationId: "Users_GetUserById",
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

        // 10. Users_UpdateStatus
        ForAction<UsersController>(
            nameof(UsersController.UpdateStatusAsync),
            expectedOperationId: "Users_UpdateStatus",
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
                    UserValidationCodes.IsActiveRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.CannotDeactivateSelf.Code,
                    ErrorPayloadLocation.Both,
                    "Admin user attempted to deactivate their own account.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to update active status was not found.");
            });

        // 11. Users_DeleteUser
        ForAction<UsersController>(
            nameof(UsersController.DeleteUserAsync),
            expectedOperationId: "Users_DeleteUser",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserValidationCodes.IdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "User ID route parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.CannotDeleteSelf.Code,
                    ErrorPayloadLocation.Both,
                    "Admin user attempted to delete their own account.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to delete was not found in the database.");
            });
    }

    public void ForAction<TController>(
        string actionMethodName,
        string expectedOperationId,
        Action<OperationMappingDefinition> configure)
    {
        var def = new OperationMappingDefinition(typeof(TController), actionMethodName, expectedOperationId);
        configure(def);
        _mappings[(typeof(TController), actionMethodName)] = def;
    }

    public OperationMappingDefinition? FindMapping(Type controllerType, string actionMethodName)
    {
        if (_mappings.TryGetValue((controllerType, actionMethodName), out var mapping))
        {
            return mapping;
        }

        return null;
    }
}
