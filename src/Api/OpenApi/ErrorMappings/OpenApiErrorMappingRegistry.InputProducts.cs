using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInputProducts()
    {
        // UC-067 Manage Shared Input Product Catalog
        ForAction<InputProductsController>(
            nameof(InputProductsController.GetCategoriesAsync),
            expectedOperationId: "InputProducts_GetCategories",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.GetPagedAsync),
            expectedOperationId: "InputProducts_GetPaged",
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
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.StatusInvalidValue);
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.GetByIdAsync),
            expectedOperationId: "InputProducts_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.CreateAsync),
            expectedOperationId: "InputProducts_Create",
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
                    InputProductValidationCodes.UnitLinksNullItem,
                    InputProductValidationCodes.UnitLinksDuplicate,
                    InputProductValidationCodes.UnitIdRequired,
                    InputProductValidationCodes.IsStockUnitRequired,
                    InputProductValidationCodes.IsPurchaseUnitRequired,
                    InputProductValidationCodes.IsDefaultPurchaseRequired);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, UnitErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code, ProductUnitErrors.Inactive.Code, ProductUnitErrors.InUse.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.ProductNameRequired,
                    InputProductValidationCodes.ProductNameTooLong,
                    InputProductValidationCodes.CategoryRequired,
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.PurchasePackageRequired,
                    InputProductValidationCodes.PurchasePackageTooLong,
                    InputProductValidationCodes.BrandTooLong,
                    InputProductValidationCodes.ManufacturerTooLong,
                    InputProductValidationCodes.ActiveIngredientTooLong,
                    InputProductValidationCodes.RegistrationCodeTooLong,
                    InputProductValidationCodes.VietGapPermittedStatusInvalidValue,
                    InputProductValidationCodes.PreHarvestIntervalDaysNegative,
                    InputProductValidationCodes.ReEntryIntervalHoursNegative,
                    InputProductValidationCodes.UsageRestrictionNoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "An input product with the same name and manufacturer already exists.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.UpdateAsync),
            expectedOperationId: "InputProducts_Update",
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
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.UnitLinksNullItem,
                    InputProductValidationCodes.UnitLinksDuplicate,
                    InputProductValidationCodes.UnitIdRequired,
                    InputProductValidationCodes.IsStockUnitRequired,
                    InputProductValidationCodes.IsPurchaseUnitRequired,
                    InputProductValidationCodes.IsDefaultPurchaseRequired);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, UnitErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code, ProductUnitErrors.Inactive.Code, ProductUnitErrors.InUse.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat,
                    InputProductValidationCodes.ProductNameRequired,
                    InputProductValidationCodes.ProductNameTooLong,
                    InputProductValidationCodes.CategoryRequired,
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.PurchasePackageRequired,
                    InputProductValidationCodes.PurchasePackageTooLong,
                    InputProductValidationCodes.BrandTooLong,
                    InputProductValidationCodes.ManufacturerTooLong,
                    InputProductValidationCodes.ActiveIngredientTooLong,
                    InputProductValidationCodes.RegistrationCodeTooLong,
                    InputProductValidationCodes.VietGapPermittedStatusInvalidValue,
                    InputProductValidationCodes.PreHarvestIntervalDaysNegative,
                    InputProductValidationCodes.ReEntryIntervalHoursNegative,
                    InputProductValidationCodes.UsageRestrictionNoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "An input product with the same name and manufacturer already exists.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.UpdateStatusAsync),
            expectedOperationId: "InputProducts_UpdateStatus",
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
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.IsActiveRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is already active.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is already retired.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.DeleteAsync),
            expectedOperationId: "InputProducts_Delete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode, ProductUnitErrors.InUse.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.InUse.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is used by campaigns or orchard inventory; retire it instead.");
            });
    }
}
