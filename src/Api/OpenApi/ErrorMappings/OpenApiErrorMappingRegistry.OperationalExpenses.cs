using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOperationalExpenses()
    {
        ForAction<OperationalExpensesController>(nameof(OperationalExpensesController.CorrectAsync),
            expectedOperationId: "OperationalExpenses_Correct", configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired, OperationalExpenseValidationCodes.IdRequired,
                    OperationalExpenseValidationCodes.CorrectionReasonInvalid, OperationalExpenseValidationCodes.CorrectionRowVersionInvalid,
                    OperationalExpenseValidationCodes.ExpenseDateRequired, OperationalExpenseValidationCodes.AmountOutOfRange,
                    OperationalExpenseValidationCodes.CategoryInvalidValue, OperationalExpenseValidationCodes.NoteTooLong);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode, OperationalExpenseErrors.NotFoundCode);
            });

        ForAction<OperationalExpensesController>(nameof(OperationalExpensesController.VoidAsync),
            expectedOperationId: "OperationalExpenses_Void", configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired, OperationalExpenseValidationCodes.IdRequired,
                    OperationalExpenseValidationCodes.CorrectionReasonInvalid, OperationalExpenseValidationCodes.CorrectionRowVersionInvalid);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode, OperationalExpenseErrors.NotFoundCode);
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.GetListAsync),
            expectedOperationId: "OperationalExpenses_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    OperationalExpenseValidationCodes.FromDateOutOfRange,
                    OperationalExpenseValidationCodes.ToDateOutOfRange,
                    OperationalExpenseValidationCodes.ToDateBeforeFromDate,
                    OperationalExpenseValidationCodes.CategoryInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.GetByIdAsync),
            expectedOperationId: "OperationalExpenses_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    OperationalExpenseValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, OperationalExpenseErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The operational expense was not found or does not belong to the orchard.");
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.CreateAsync),
            expectedOperationId: "OperationalExpenses_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    OperationalExpenseValidationCodes.ExpenseDateRequired,
                    OperationalExpenseValidationCodes.AmountRequired,
                    OperationalExpenseValidationCodes.AmountOutOfRange,
                    OperationalExpenseValidationCodes.CategoryRequired,
                    OperationalExpenseValidationCodes.CategoryInvalidValue,
                    OperationalExpenseValidationCodes.NoteTooLong,
                    OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related care task was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related crop season was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, OperationalExpenseErrors.RelatedCareTaskCancelled.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The related care task is cancelled.");
            });
    }
}
