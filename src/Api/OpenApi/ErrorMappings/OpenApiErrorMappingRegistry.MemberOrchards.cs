using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterMemberOrchards()
    {
        ForAction<OwnedOrchardsController>(
            nameof(OwnedOrchardsController.GetPagedAsync),
            expectedOperationId: "OwnedOrchards_GetPaged",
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
                    CommonValidationCodes.SearchTermTooLong);
            });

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
                    MemberOrchardValidationCodes.OrchardNameInvalidUnicode,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    OrchardErrors.BoundaryModificationForbidden.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The administrative update includes a boundaryPolygon property.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized orchard name is already in use under the enforced name key.");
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
                    MemberOrchardValidationCodes.TargetOwnerIdRequired,
                    MemberOrchardValidationCodes.OrchardNameRequired,
                    MemberOrchardValidationCodes.OrchardNameTooLong,
                    MemberOrchardValidationCodes.OrchardNameInvalidUnicode,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected orchard owner was not found.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.OwnerInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The selected orchard owner is inactive.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized orchard name is already in use under the enforced name key.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetAvailableAsync),
            expectedOperationId: "MemberOrchards_GetAvailable",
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
    }
}
