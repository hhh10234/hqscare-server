using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCooperativeVietGapProtocols()
    {
        // VarietyLifecycles_AcknowledgeAdoption
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.AcknowledgeAdoptionAsync),
            expectedOperationId: "VarietyLifecycles_AcknowledgeAdoption",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode,
                    VarietyLifecycleErrors.AdoptionNotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyLifecycleErrors.AdoptionSupersededCode);
            });

        // VarietyLifecycles_GetExceptions (UC-088 list)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetExceptionsAsync),
            expectedOperationId: "VarietyLifecycles_GetExceptions",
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

        // VarietyLifecycles_ReviewException (UC-088 decision)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.ReviewExceptionAsync),
            expectedOperationId: "VarietyLifecycles_ReviewException",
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
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.ExceptionDecisionRequired,
                    VarietyLifecycleValidationCodes.ExceptionDecisionInvalid,
                    VarietyLifecycleValidationCodes.ReviewDecisionNoteRequired,
                    VarietyLifecycleValidationCodes.ReviewDecisionNoteTooLong,
                    VarietyLifecycleValidationCodes.ReviewerCredentialRefRequired,
                    VarietyLifecycleValidationCodes.ReviewerCredentialRefTooLong);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.AdjustmentReasonRequired.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.ExceptionAdjustmentNotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested protocol exception adjustment was not found.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.ExceptionAlreadyReviewedCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.InvalidAdjustmentStatusTransition.Code,
                    CommonErrors.ConcurrencyConflict.Code);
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
