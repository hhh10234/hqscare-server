using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.FruitTypes.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterFruitTypes()
    {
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
            nameof(FruitTypesController.GetNameOptionsAsync),
            expectedOperationId: "FruitTypes_GetNameOptions",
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
            nameof(FruitTypesController.CreateByNameAsync),
            expectedOperationId: "FruitTypes_CreateByName",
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
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.NameInvalidUnicode,
                    FruitTypeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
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
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.NameInvalidUnicode,
                    FruitTypeValidationCodes.DescriptionTooLong);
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
                    FruitTypeValidationCodes.NameInvalidUnicode,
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
    }
}
