using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterVarietyLifecycles()
    {
        ForAction<VarietyLifecyclesController>(nameof(VarietyLifecyclesController.ExtendAsync),
            expectedOperationId: "VarietyLifecycles_Extend", configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.ReasonTooLong, VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId);
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, VarietyLifecycleErrors.ChangeSummaryRequiredCode);
                mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, VarietyLifecycleErrors.ImpactChanged.Code);
            });

        ForAction<VarietyLifecyclesController>(nameof(VarietyLifecyclesController.DeleteDraftAsync),
            expectedOperationId: "VarietyLifecycles_DeleteDraft", configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired, VarietyLifecycleValidationCodes.RowVersionInvalid);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode, VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.DraftDeletionNotAllowed.Code);
            });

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
                    VarietyLifecycleErrors.AdoptionSupersededCode,
                    CropSeasonErrors.ProtocolScopeExcluded.Code,
                    CropSeasonErrors.ProtocolNotEffective.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code);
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
                    CropSeasonErrors.CarePlanOccurrenceDateOutOfRange.Code,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.InvalidAdjustmentStatusTransition.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        // VarietyLifecycles_Create (UC-045)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.CreateAsync),
            expectedOperationId: "VarietyLifecycles_Create",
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
                    VarietyLifecycleValidationCodes.VarietyIdRequired,
                    VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid,
                    VarietyLifecycleValidationCodes.EffectiveDateRequired,
                    VarietyLifecycleValidationCodes.ProtocolCodeRequired,
                    VarietyLifecycleValidationCodes.ProtocolCodeTooLong,
                    VarietyLifecycleValidationCodes.ProtocolNameRequired,
                    VarietyLifecycleValidationCodes.ProtocolNameTooLong,
                    VarietyLifecycleValidationCodes.StandardCodeRequired,
                    VarietyLifecycleValidationCodes.StandardCodeTooLong,
                    VarietyLifecycleValidationCodes.StandardVersionRequired,
                    VarietyLifecycleValidationCodes.StandardVersionTooLong,
                    VarietyLifecycleValidationCodes.TechnicalReferenceTooLong,
                    VarietyLifecycleValidationCodes.ScopeTypeInvalid,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsRequired,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefRequired,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong,
                    VarietyLifecycleValidationCodes.ChangeSummaryTooLong,
                    VarietyLifecycleValidationCodes.StagesRequired,
                    VarietyLifecycleValidationCodes.StagesElementRequired,
                    VarietyLifecycleValidationCodes.StageOrderInvalid,
                    VarietyLifecycleValidationCodes.StageOrderDuplicate,
                    VarietyLifecycleValidationCodes.StageNameRequired,
                    VarietyLifecycleValidationCodes.StageNameTooLong,
                    VarietyLifecycleValidationCodes.StageDescriptionTooLong,
                    VarietyLifecycleValidationCodes.VietGapClauseRefTooLong,
                    VarietyLifecycleValidationCodes.SeasonalStagesNotNull,
                    VarietyLifecycleValidationCodes.SeasonalStagesRequired,
                    VarietyLifecycleValidationCodes.SeasonalStagesElementRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate,
                    VarietyLifecycleValidationCodes.SeasonalStageNameRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageNameTooLong,
                    VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid,
                    VarietyLifecycleValidationCodes.TransitionCriteriaTooLong,
                    VarietyLifecycleValidationCodes.CareActionsNotNull,
                    VarietyLifecycleValidationCodes.CareActionsElementRequired,
                    VarietyLifecycleValidationCodes.CareTypeRequired,
                    VarietyLifecycleValidationCodes.CareTypeTooLong,
                    VarietyLifecycleValidationCodes.RecurrenceInvalid,
                    VarietyLifecycleValidationCodes.RecurringRuleInvalid,
                    VarietyLifecycleValidationCodes.OneTimeRuleInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision,
                    VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid,
                    VarietyLifecycleValidationCodes.EnforcementLevelInvalid,
                    VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid,
                    VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong,
                    VarietyLifecycleValidationCodes.RecommendedDosageTooLong,
                    VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.ProhibitedInputProductCode,
                    VarietyLifecycleErrors.InvalidEffectiveRange.Code,
                    VarietyLifecycleErrors.ChangeSummaryRequiredCode,
                    VarietyLifecycleErrors.ApproverCredentialsRequiredCode,
                    VarietyLifecycleErrors.DesignatedOrchardsRequiredCode,
                    VarietyLifecycleErrors.InvalidExpectedDurationDaysCode,
                    VarietyLifecycleErrors.InvalidToleranceDaysCode,
                    VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode,
                    InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode,
                    VarietyLifecycleErrors.ImpactChanged.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        // VarietyLifecycles_Update (UC-046)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.UpdateAsync),
            expectedOperationId: "VarietyLifecycles_Update",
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
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid,
                    VarietyLifecycleValidationCodes.EffectiveDateRequired,
                    VarietyLifecycleValidationCodes.RowVersionRequired,
                    VarietyLifecycleValidationCodes.RowVersionInvalid,
                    VarietyLifecycleValidationCodes.ReasonTooLong,
                    VarietyLifecycleValidationCodes.ProtocolNameRequired,
                    VarietyLifecycleValidationCodes.ProtocolNameTooLong,
                    VarietyLifecycleValidationCodes.StandardCodeRequired,
                    VarietyLifecycleValidationCodes.StandardCodeTooLong,
                    VarietyLifecycleValidationCodes.StandardVersionRequired,
                    VarietyLifecycleValidationCodes.StandardVersionTooLong,
                    VarietyLifecycleValidationCodes.TechnicalReferenceTooLong,
                    VarietyLifecycleValidationCodes.ScopeTypeInvalid,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsRequired,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefRequired,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong,
                    VarietyLifecycleValidationCodes.ChangeSummaryTooLong,
                    VarietyLifecycleValidationCodes.StagesRequired,
                    VarietyLifecycleValidationCodes.StagesElementRequired,
                    VarietyLifecycleValidationCodes.StageOrderInvalid,
                    VarietyLifecycleValidationCodes.StageOrderDuplicate,
                    VarietyLifecycleValidationCodes.StageNameRequired,
                    VarietyLifecycleValidationCodes.StageNameTooLong,
                    VarietyLifecycleValidationCodes.StageDescriptionTooLong,
                    VarietyLifecycleValidationCodes.VietGapClauseRefTooLong,
                    VarietyLifecycleValidationCodes.SeasonalStagesNotNull,
                    VarietyLifecycleValidationCodes.SeasonalStagesRequired,
                    VarietyLifecycleValidationCodes.SeasonalStagesElementRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate,
                    VarietyLifecycleValidationCodes.SeasonalStageNameRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageNameTooLong,
                    VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid,
                    VarietyLifecycleValidationCodes.TransitionCriteriaTooLong,
                    VarietyLifecycleValidationCodes.CareActionsNotNull,
                    VarietyLifecycleValidationCodes.CareActionsElementRequired,
                    VarietyLifecycleValidationCodes.CareTypeRequired,
                    VarietyLifecycleValidationCodes.CareTypeTooLong,
                    VarietyLifecycleValidationCodes.RecurrenceInvalid,
                    VarietyLifecycleValidationCodes.RecurringRuleInvalid,
                    VarietyLifecycleValidationCodes.OneTimeRuleInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision,
                    VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid,
                    VarietyLifecycleValidationCodes.EnforcementLevelInvalid,
                    VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid,
                    VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong,
                    VarietyLifecycleValidationCodes.RecommendedDosageTooLong,
                    VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode,
                    VarietyLifecycleErrors.InvalidEffectiveRange.Code,
                    VarietyLifecycleErrors.ProhibitedInputProductCode,
                    VarietyLifecycleErrors.ApproverCredentialsRequiredCode,
                    VarietyLifecycleErrors.ChangeSummaryRequiredCode,
                    VarietyLifecycleErrors.DesignatedOrchardsRequiredCode,
                    VarietyLifecycleErrors.InvalidExpectedDurationDaysCode,
                    VarietyLifecycleErrors.InvalidToleranceDaysCode,
                    VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode,
                    InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode,
                    VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode,
                    VarietyLifecycleErrors.ImpactChanged.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        ForAction<VarietyLifecyclesController>(nameof(VarietyLifecyclesController.PreviewAsync),
            expectedOperationId: "VarietyLifecycles_Preview", configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                var create = FindMapping(typeof(VarietyLifecyclesController), nameof(VarietyLifecyclesController.CreateAsync))!;
                var update = FindMapping(typeof(VarietyLifecyclesController), nameof(VarietyLifecyclesController.UpdateAsync))!;
                mapping.ExplicitErrors.AddRange(create.ExplicitErrors.Concat(update.ExplicitErrors)
                    .Where(error => error.StatusCode is StatusCodes.Status400BadRequest or StatusCodes.Status404NotFound)
                    .Distinct());
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.PreviewProposalRequired);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code, VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        // VarietyLifecycles_GetById
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetByIdAsync),
            expectedOperationId: "VarietyLifecycles_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The cooperative variety lifecycle protocol was not found or is not accessible to the caller.");
            });

        // VarietyLifecycles_GetCurrentByVariety
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetCurrentByVarietyAsync),
            expectedOperationId: "VarietyLifecycles_GetCurrentByVariety",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.VarietyIdRequired,
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The current cooperative variety lifecycle protocol was not found for the specified variety.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.ScopeConflict.Code);
            });

        // VarietyLifecycles_GetPaged
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetPagedAsync),
            expectedOperationId: "VarietyLifecycles_GetPaged",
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
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.ScopeConflict.Code);
            });

        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetWriteModeAsync),
            expectedOperationId: "VarietyLifecycles_GetWriteMode",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.VarietyIdRequired);
            });

        // VarietyLifecycles_GetVersions
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetVersionsAsync),
            expectedOperationId: "VarietyLifecycles_GetVersions",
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
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The cooperative variety lifecycle protocol was not found or is not accessible to the caller.");
            });
    }
}
