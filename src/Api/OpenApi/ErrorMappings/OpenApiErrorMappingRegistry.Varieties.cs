using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterVarieties()
    {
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
            nameof(VarietiesController.GetNameOptionsAsync),
            expectedOperationId: "Varieties_GetNameOptions",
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
            nameof(VarietiesController.CreateByNameAsync),
            expectedOperationId: "Varieties_CreateByName",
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
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.NameInvalidUnicode,
                    VarietyValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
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
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.NameInvalidUnicode,
                    VarietyValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected fruit type does not exist.");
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
                    VarietyValidationCodes.NameInvalidUnicode,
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
    }
}
