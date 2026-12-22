using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterUnits()
    {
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
                    UnitValidationCodes.InputProductIdInvalid,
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
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.InputProductLinksNullItem,
                    UnitValidationCodes.InputProductLinksDuplicate,
                    UnitValidationCodes.InputProductIdRequired,
                    UnitValidationCodes.IsStockUnitRequired,
                    UnitValidationCodes.IsPurchaseUnitRequired,
                    UnitValidationCodes.IsDefaultPurchaseRequired);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code, ProductUnitErrors.Inactive.Code, ProductUnitErrors.InUse.Code);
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
            nameof(UnitsController.GetNameOptionsAsync),
            expectedOperationId: "Units_GetNameOptions",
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
                    UnitValidationCodes.InputProductIdInvalid,
                    UnitValidationCodes.StatusInvalidValue);
            });

        ForAction<UnitsController>(
            nameof(UnitsController.CreateByNameAsync),
            expectedOperationId: "Units_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.InputProductLinksNullItem,
                    UnitValidationCodes.InputProductLinksDuplicate,
                    UnitValidationCodes.InputProductIdRequired,
                    UnitValidationCodes.IsStockUnitRequired,
                    UnitValidationCodes.IsPurchaseUnitRequired,
                    UnitValidationCodes.IsDefaultPurchaseRequired);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code, ProductUnitErrors.Inactive.Code, ProductUnitErrors.InUse.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The internally assigned code conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The requested name conflicts with an existing unit.");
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
                    UnitValidationCodes.InputProductLinksNullItem,
                    UnitValidationCodes.InputProductLinksDuplicate,
                    UnitValidationCodes.InputProductIdRequired,
                    UnitValidationCodes.IsStockUnitRequired,
                    UnitValidationCodes.IsPurchaseUnitRequired,
                    UnitValidationCodes.IsDefaultPurchaseRequired);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code, ProductUnitErrors.Inactive.Code, ProductUnitErrors.InUse.Code);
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
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode, ProductUnitErrors.InUse.Code);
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
    }
}
