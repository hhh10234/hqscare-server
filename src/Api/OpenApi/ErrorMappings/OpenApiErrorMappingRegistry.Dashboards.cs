using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Dashboards.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterDashboards()
    {
        // Dashboards_GetOrchardOperationalDashboard
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetOrchardOperationalDashboardAsync),
            expectedOperationId: "Dashboards_GetOrchardOperationalDashboard",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    DashboardValidationCodes.OrchardIdInvalid,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "The provided orchard ID is empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.SelectionRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The owner has multiple orchards, no explicit target, and no unambiguous first-boundary orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.OrchardNotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "No matching owned orchard was found for the current user.");
            });

        // Dashboards_GetOrchardOperationalIndicator
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetOrchardOperationalIndicatorAsync),
            expectedOperationId: "Dashboards_GetOrchardOperationalIndicator",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.IndicatorInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    DashboardValidationCodes.OrchardIdInvalid,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "The provided orchard ID is empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.SelectionRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The owner has multiple orchards, no explicit target, and no unambiguous first-boundary orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.OrchardNotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "No matching owned orchard was found for the current user.");
            });

        // Dashboards_GetCooperativeCoordinationDashboard
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetCooperativeCoordinationDashboardAsync),
            expectedOperationId: "Dashboards_GetCooperativeCoordinationDashboard",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
            });

        // Dashboards_GetCooperativeCoordinationIndicator
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetCooperativeCoordinationIndicatorAsync),
            expectedOperationId: "Dashboards_GetCooperativeCoordinationIndicator",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.IndicatorInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // Dashboards_GetRecordDetail
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetRecordDetailAsync),
            expectedOperationId: "Dashboards_GetRecordDetail",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.RecordTypeInvalid,
                    DashboardValidationCodes.RecordIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested record was not found or is out of scope.");
            });
    }
}
