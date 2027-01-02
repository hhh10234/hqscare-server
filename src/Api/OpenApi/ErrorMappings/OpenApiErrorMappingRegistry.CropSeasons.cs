using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.CareSchedule.Validation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.SeasonProductionSummaries.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCropSeasons()
    {
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.UpdateAsync),
            expectedOperationId: "CropSeasons_Update",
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
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat,
                    CropSeasonValidationCodes.ZoneIdRequired,
                    CropSeasonValidationCodes.VarietyIdRequired,
                    CropSeasonValidationCodes.CurrentLifecycleStageIdRequired,
                    CropSeasonValidationCodes.BaselineLifecycleIdRequired,
                    CropSeasonValidationCodes.InitialSeasonalStageIdRequired,
                    CropSeasonValidationCodes.StartDateRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.SeasonNameRequired.Code,
                    CropSeasonErrors.SeasonNameTooLong.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.VarietyMismatch.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    CropSeasonErrors.InitialSeasonalStageMismatch.Code,
                    CropSeasonErrors.NoActivePlantsInZone.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.EditFieldsLocked.Code,
                    CropSeasonErrors.ActiveSeasonAlreadyExists.Code,
                    CropSeasonErrors.ProtocolNotPublished.Code,
                    CropSeasonErrors.ProtocolNotEffective.Code,
                    CropSeasonErrors.ProtocolScopeExcluded.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code);
            });

        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CloseAsync),
            expectedOperationId: "CropSeasons_Close",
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
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat,
                    CropSeasonValidationCodes.ReviewDateRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.UnfinishedTasksRemain.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    MemberOrchardErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.UnresolvedMandatoryObligations.Code,
                    ZoneErrors.MapReadLimitExceeded.Code);
            });

        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CancelAsync),
            expectedOperationId: "CropSeasons_Cancel",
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
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat,
                    CropSeasonValidationCodes.CancelReasonInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.CancelDependenciesExist.Code);
            });

        // CropSeasons_CompareCropSeasons
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CompareCropSeasonsAsync),
            expectedOperationId: "CropSeasons_CompareCropSeasons",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonComparisonValidationCodes.ZoneIdRequired,
                    CropSeasonComparisonValidationCodes.SeasonIdsRequired,
                    CropSeasonComparisonValidationCodes.SeasonIdRequired,
                    CropSeasonComparisonValidationCodes.MinimumSeasonsRequired,
                    CropSeasonComparisonValidationCodes.MaximumSeasonsExceeded,
                    CropSeasonComparisonValidationCodes.DuplicateSeasonsNotAllowed);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested zone does not exist.");
            });

        // CropSeasons_GetSeasonProductionSummaryPreview
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetSeasonProductionSummaryPreviewAsync),
            expectedOperationId: "CropSeasons_GetSeasonProductionSummaryPreview",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    SeasonProductionSummaryErrors.AlreadyPublishedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The production summary for this season has already been published.");
            });

        // CropSeasons_PublishSeasonProductionSummary
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.PublishSeasonProductionSummaryAsync),
            expectedOperationId: "CropSeasons_PublishSeasonProductionSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    SeasonProductionSummaryErrors.AlreadyPublishedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The production summary for this season has already been published.");
            });

        // CropSeasons_GetPublishedSeasonProductionSummary
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetPublishedSeasonProductionSummaryAsync),
            expectedOperationId: "CropSeasons_GetPublishedSeasonProductionSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
            });

        // CropSeasons_Create (UC-047)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CreateAsync),
            expectedOperationId: "CropSeasons_Create",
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
                    CropSeasonValidationCodes.MemberOrchardIdRequired,
                    CropSeasonValidationCodes.ZoneIdRequired,
                    CropSeasonValidationCodes.VarietyIdRequired,
                    CropSeasonValidationCodes.CurrentLifecycleStageIdRequired,
                    CropSeasonValidationCodes.BaselineLifecycleIdRequired,
                    CropSeasonValidationCodes.InitialSeasonalStageIdRequired,
                    CropSeasonValidationCodes.StartDateRequired,
                    CropSeasonValidationCodes.SeasonNameRequired,
                    CropSeasonValidationCodes.SeasonNameTooLong);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NoActivePlantsInZone.Code,
                    CropSeasonErrors.InitialSeasonalStageMismatch.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.CrossOrchardExpense.Code,
                    CropSeasonErrors.SeasonNameRequired.Code,
                    CropSeasonErrors.VarietyMismatch.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.ActiveSeasonAlreadyExists.Code,
                    CropSeasonErrors.ProtocolNotPublished.Code,
                    CropSeasonErrors.ProtocolNotEffective.Code,
                    CropSeasonErrors.ProtocolScopeExcluded.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code);
            });

        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.RenameAsync),
            expectedOperationId: "CropSeasons_Rename",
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
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.SeasonNameRequired,
                    CropSeasonValidationCodes.SeasonNameTooLong,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNameRequired.Code,
                    CropSeasonErrors.SeasonNameTooLong.Code,
                    CropSeasonErrors.SeasonNotActive.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or is outside the orchard owner's scope.");
            });

        // CropSeasons_ApplyCarePlan (UC-048)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.ApplyCarePlanAsync),
            expectedOperationId: "CropSeasons_ApplyCarePlan",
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
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    VarietyLifecycleErrors.SeasonalStagesRequired.Code,
                    CropSeasonErrors.InitialSeasonalStageMismatch.Code,
                    CropSeasonErrors.OneTimeExpectedDateRequired.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.CarePlanDateOutOfRange.Code,
                    CropSeasonErrors.NoActivePlantsInZone.Code,
                    CropSeasonErrors.InvalidCareActionInOneTimeDates.Code,
                    CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested baseline variety lifecycle was not found.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.CarePlanAlreadyApplied.Code,
                    CropSeasonErrors.ProtocolNotPublished.Code,
                    CropSeasonErrors.ProtocolNotEffective.Code,
                    CropSeasonErrors.ProtocolScopeExcluded.Code,
                    VarietyLifecycleErrors.ScopeConflict.Code);
            });

        // CropSeasons_ReviewStage (UC-050)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.ReviewStageAsync),
            expectedOperationId: "CropSeasons_ReviewStage",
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
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.StageIdRequired,
                    CropSeasonValidationCodes.ReviewDateRequired,
                    CropSeasonValidationCodes.ObservationsRequired,
                    CropSeasonValidationCodes.ObservationsTooLong,
                    CropSeasonValidationCodes.DecisionRequired,
                    CropSeasonValidationCodes.DecisionInvalid,
                    CropSeasonValidationCodes.ReasonRequired,
                    CropSeasonValidationCodes.ReasonTooLong,
                    CropSeasonValidationCodes.NextReviewDateRequired,
                    CropSeasonValidationCodes.NextReviewDateInvalid,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.InvalidStageTransition.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.CarePlanDateOutOfRange.Code,
                    CropSeasonErrors.UnfinishedTasksRemain.Code,
                    CropSeasonErrors.BaselineLifecycleRequired.Code,
                    CropSeasonErrors.BaselineLifecycleMismatch.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    CropSeasonErrors.SeasonalStageNotFound.Code,
                    CropSeasonErrors.InvalidCareActionInOneTimeDates.Code,
                    CropSeasonErrors.OneTimeExpectedDateRequired.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.StageNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CropSeasonErrors.UnresolvedMandatoryObligations.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot transition stage while due mandatory VietGAP obligations remain unresolved.");
            });

        // CropSeasons_AdjustCarePlan (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.AdjustCarePlanAsync),
            expectedOperationId: "CropSeasons_AdjustCarePlan",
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
                    CropSeasonValidationCodes.IdRequired,
                    AdjustCarePlanValidationCodes.CareActionIdRequired,
                    AdjustCarePlanValidationCodes.AdjustedRuleRequired,
                    AdjustCarePlanValidationCodes.AdjustedRuleTooLong,
                    AdjustCarePlanValidationCodes.ReasonRequired,
                    AdjustCarePlanValidationCodes.ReasonTooLong,
                    AdjustCarePlanValidationCodes.EffectiveDateRequired,
                    AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive,
                    AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue,
                    AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.CarePlanDateOutOfRange.Code,
                    CropSeasonErrors.AdjustmentReasonRequired.Code,
                    CropSeasonErrors.InvalidAdjustmentPayload.Code,
                    CropSeasonErrors.TargetStageMismatch.Code,
                    CropSeasonErrors.OneTimeDateNotAllowedForRecurring.Code,
                    CropSeasonErrors.InvalidCycleIntervalDays.Code,
                    CropSeasonErrors.CycleIntervalNotAllowedForOneTime.Code,
                    CropSeasonErrors.AdjustmentAlreadyExistsForDate.Code,
                    CropSeasonErrors.AppliedTimestampRequired.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode,
                    CropSeasonErrors.StageNotFound.Code,
                    CropSeasonErrors.CareActionNotFound.Code,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.BackdatedAdjustmentConflict.Code,
                    CropSeasonErrors.AdjustmentChainBlocked.Code,
                    CropSeasonErrors.CarePlanOccurrenceDateOutOfRange.Code,
                    CropSeasonErrors.AdjustmentBacklogPending.Code,
                    CropSeasonErrors.AdjustmentOrderViolation.Code,
                    CropSeasonErrors.InvalidAdjustmentStatusTransition.Code,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CropSeasonErrors.PendingExceptionAlreadyExists.Code);
            });

        // CropSeasons_GetSeasonalCarePlan (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetSeasonalCarePlanAsync),
            expectedOperationId: "CropSeasons_GetSeasonalCarePlan",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CropSeasonErrors.CarePlanReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Care plan overview exceeded the bounded read limit of 200 expected cares.");
            });

        // CropSeasons_GetCarePlanAdjustments (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetCarePlanAdjustmentsAsync),
            expectedOperationId: "CropSeasons_GetCarePlanAdjustments",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    AdjustCarePlanValidationCodes.LimitOutOfRange,
                    AdjustCarePlanValidationCodes.CursorInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode);
            });

        // CropSeasons_GetById
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetByIdAsync),
            expectedOperationId: "CropSeasons_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the orchard.");
            });

        // CropSeasons_GetPaged
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetPagedAsync),
            expectedOperationId: "CropSeasons_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.MemberOrchardIdRequired,
                    CropSeasonValidationCodes.ZoneIdRequired,
                    CropSeasonValidationCodes.VarietyIdRequired,
                    CropSeasonValidationCodes.StatusInvalidValue,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested member orchard was not found or does not belong to the current user.");
            });

        // CropSeasons_GetCareSchedule (UC-051 convenience)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetCareScheduleAsync),
            expectedOperationId: "CropSeasons_GetCareSchedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.CropSeasonIdInvalid,
                    CommonValidationCodes.ZoneIdInvalid,
                    CommonValidationCodes.StageIdInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CareScheduleValidationCodes.DateRangeInvalid,
                    CareScheduleValidationCodes.CareTypeInvalid,
                    CareScheduleValidationCodes.StatusInvalid,
                    CareScheduleValidationCodes.OperationalStateInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    CareScheduleErrors.ConsistentReadUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Consistent read snapshot isolation is unavailable.");
            });

        ForAction<CropSeasonsController>(nameof(CropSeasonsController.GetYieldHistoryAsync), "CropSeasons_GetYieldHistory", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, CropSeasonValidationCodes.IdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, CropSeasonErrors.NotFoundCode);
        });

        ForAction<CropSeasonsController>(nameof(CropSeasonsController.SetExpectedYieldAsync), "CropSeasons_SetExpectedYield", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, CropSeasonValidationCodes.IdRequired, CropSeasonValidationCodes.RowVersionRequired, CropSeasonValidationCodes.RowVersionInvalidFormat);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, CropSeasonErrors.ExpectedYieldInvalidCode,
                CropSeasonErrors.SeasonNotActive.Code);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, CropSeasonErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code);
        });
    }
}
