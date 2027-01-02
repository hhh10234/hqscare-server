using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.ProtocolCompliance.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterReports()
    {
        ForAction<ReportsController>(
            nameof(ReportsController.GetProtocolDeviationDetailAsync),
            expectedOperationId: "Reports_GetProtocolDeviationDetail",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ProtocolComplianceValidationCodes.AdjustmentIdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "The adjustment identifier is required.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CarePlanAdjustmentErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested protocol deviation was not found.");
            });

        // Reports_GetProtocolCompliance (UC-089 summary report)
        ForAction<ReportsController>(
            nameof(ReportsController.GetProtocolComplianceAsync),
            expectedOperationId: "Reports_GetProtocolCompliance",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ProtocolComplianceValidationCodes.SeasonStatusInvalidValue,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Season status filter is invalid.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ProtocolComplianceValidationCodes.PeriodEndBeforeStart,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "The report period ends before it starts.");
            });

        // Reports_GetOrchardProtocolComplianceDetail (UC-089 orchard drill-down)
        ForAction<ReportsController>(
            nameof(ReportsController.GetOrchardProtocolComplianceDetailAsync),
            expectedOperationId: "Reports_GetOrchardProtocolComplianceDetail",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ProtocolComplianceValidationCodes.OrchardIdRequired,
                    ProtocolComplianceValidationCodes.SeasonStatusInvalidValue,
                    ProtocolComplianceValidationCodes.PeriodEndBeforeStart);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested member orchard was not found.");
            });
    }
}
