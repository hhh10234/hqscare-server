using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCareTasks()
    {
        // O1: CareTasks_CreateOrReturnWorkerInvitation
        ForAction<CareTasksController>(
            nameof(CareTasksController.CreateOrReturnWorkerInvitationAsync),
            expectedOperationId: "CareTasks_CreateOrReturnWorkerInvitation",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.TaskRowVersionRequired,
                    WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvitationNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Worker invitations require a Scheduled or InProgress care task using Worker execution mode.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.SecurityStateUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // O2: CareTasks_GetWorkerInvitation
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetWorkerInvitationAsync),
            expectedOperationId: "CareTasks_GetWorkerInvitation",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.InvitationNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    WorkerPortalErrors.SecurityStateUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Worker portal invitation state or key material is unavailable.");
            });

        // O3: CareTasks_RevokeWorkerInvitation
        ForAction<CareTasksController>(
            nameof(CareTasksController.RevokeWorkerInvitationAsync),
            expectedOperationId: "CareTasks_RevokeWorkerInvitation",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.TaskRowVersionRequired,
                    WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // O4: CareTasks_GetWorkerRejoinRequests
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetWorkerRejoinRequestsAsync),
            expectedOperationId: "CareTasks_GetWorkerRejoinRequests",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalValidationCodes.PageWindowExceeded,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit exceeded for owner rejoin request polling.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Distributed rate limiting authority is unavailable.");
            });

        // O5: CareTasks_ApproveWorkerRejoinRequest
        ForAction<CareTasksController>(
            nameof(CareTasksController.ApproveWorkerRejoinRequestAsync),
            expectedOperationId: "CareTasks_ApproveWorkerRejoinRequest",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.RequestIdRequired,
                    WorkerPortalValidationCodes.RequestRowVersionRequired,
                    WorkerPortalValidationCodes.RequestRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.TaskRowVersionRequired,
                    WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.SelectedWorkerIdRequired,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.RequestNotFound.Code,
                    WorkerErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    WorkerPortalErrors.TaskAlreadyAssigned.Code,
                    WorkerPortalErrors.RequestNotPending.Code,
                    WorkerPortalErrors.RequestExpired.Code);
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit exceeded for owner rejoin mutation.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // O6: CareTasks_DenyWorkerRejoinRequest
        ForAction<CareTasksController>(
            nameof(CareTasksController.DenyWorkerRejoinRequestAsync),
            expectedOperationId: "CareTasks_DenyWorkerRejoinRequest",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.RequestIdRequired,
                    WorkerPortalValidationCodes.RequestRowVersionRequired,
                    WorkerPortalValidationCodes.RequestRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.TaskRowVersionRequired,
                    WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.RequestNotFound.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    WorkerPortalErrors.RequestNotPending.Code,
                    WorkerPortalErrors.RequestExpired.Code);
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit exceeded for owner rejoin mutation.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // O7: CareTasks_ReserveWorkerRejoinAdmission
        ForAction<CareTasksController>(
            nameof(CareTasksController.ReserveWorkerRejoinAdmissionAsync),
            expectedOperationId: "CareTasks_ReserveWorkerRejoinAdmission",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.AdmissionReceiptIdRequired,
                    WorkerPortalValidationCodes.AdmissionReceiptIdTooLong,
                    WorkerPortalValidationCodes.TaskRowVersionRequired,
                    WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    WorkerPortalErrors.AdmissionReceiptUnavailable.Code,
                    WorkerPortalErrors.AdmissionSeatBusy.Code);
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit exceeded for owner rejoin reservation.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.GetExecutedTasksAsync),
            expectedOperationId: "CareTasks_GetExecutedTasks",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.StatusInvalidValue,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CareTaskValidationCodes.FromDateOutOfRange,
                    CareTaskValidationCodes.ToDateOutOfRange,
                    CareTaskValidationCodes.FromDateGreaterThanToDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.GetLaborCostAsync),
            expectedOperationId: "CareTasks_GetLaborCost",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The care task was not found or does not belong to the orchard.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.RecordLaborCostAsync),
            expectedOperationId: "CareTasks_RecordLaborCost",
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
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    CareTaskValidationCodes.TotalLaborCostRequired,
                    CareTaskValidationCodes.TotalLaborCostOutOfRange,
                    CareTaskValidationCodes.LaborCostNoteTooLong,
                    CareTaskValidationCodes.CorrectionReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.LaborCostCorrectionReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode, "A reason is required when correcting a recorded labor cost.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.LaborCostUnchanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The corrected labor cost and note equal the recorded values.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.InvalidLaborCost.Code,
                    ErrorPayloadLocation.ErrorCode, "The labor cost, note, or correction reason is outside the supported range.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The care task was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, CareTaskErrors.LaborCostNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode, "Labor cost can only be recorded for a completed or verified care task.");
            });

        // CareTasks_GetPaged
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetPagedAsync),
            expectedOperationId: "CareTasks_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.MemberOrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CareTaskValidationCodes.StatusInvalidValue,
                    CareTaskValidationCodes.TaskTypeInvalidValue,
                    CareTaskValidationCodes.FromDateGreaterThanToDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.GetProgressUpdatesAsync),
            expectedOperationId: "CareTasks_GetProgressUpdates",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
            });

        // CareTasks_GetById
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetByIdAsync),
            expectedOperationId: "CareTasks_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
            });

        // CareTasks_CreateRoutine (UC-052)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CreateRoutineAsync),
            expectedOperationId: "CareTasks_CreateRoutine",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TargetScopeInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.CropSeasonIdRequired,
                    CareTaskValidationCodes.CropSeasonStageIdRequired,
                    CareTaskValidationCodes.TargetZoneIdRequired,
                    CareTaskValidationCodes.TargetRowIdRequired,
                    CareTaskValidationCodes.TargetPlantIdRequired,
                    CareTaskValidationCodes.SpecificPlantIdsRequired,
                    CareTaskValidationCodes.SpecificPlantIdsDuplicate,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.PastExecutionDateNotAllowed.Code,
                    CareTaskErrors.ExecutionDateOutsideDueWindow.Code,
                    CareTaskErrors.InvalidStructuralAdjustmentInterval.Code,
                    CareTaskErrors.AmbiguousCarePlanAdjustment.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.StageNotFound.Code,
                    CropSeasonErrors.CareActionNotFound.Code,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.CropSeasonNotActive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Routine care task can only be created for an active crop season.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CareTaskErrors.ExpectedCareTaskAlreadyExists.Code);
            });

        // CareTasks_Schedule
        ForAction<CareTasksController>(
            nameof(CareTasksController.ScheduleAsync),
            expectedOperationId: "CareTasks_Schedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TargetScopeInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.TargetZoneIdRequired,
                    CareTaskValidationCodes.TargetRowIdRequired,
                    CareTaskValidationCodes.TargetPlantIdRequired,
                    CareTaskValidationCodes.SpecificPlantIdsRequired,
                    CareTaskValidationCodes.SpecificPlantIdsDuplicate,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.ExecutionDateOutsideDueWindow.Code,
                    CareTaskErrors.PastExecutionDateNotAllowed.Code,
                    CareTaskErrors.InvalidResourceQuantity.Code,
                    CareTaskErrors.InvalidStructuralAdjustmentInterval.Code,
                    CareTaskErrors.AmbiguousCarePlanAdjustment.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The task cannot be scheduled in its current state, stage, or expected care occurrence.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code);
            });

        // CareTasks_UpdateDetails (UC-053)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UpdateDetailsAsync),
            expectedOperationId: "CareTasks_UpdateDetails",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.DetailsLockedAfterStart.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Execution details cannot be modified after the care task has started.");
            });

        // CareTasks_UpdateNotes (UC-053 alt 1)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UpdateNotesAsync),
            expectedOperationId: "CareTasks_UpdateNotes",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
            });

        // CareTasks_Reschedule (UC-054)
        ForAction<CareTasksController>(
            nameof(CareTasksController.RescheduleAsync),
            expectedOperationId: "CareTasks_Reschedule",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.NewExecutionDateRequired,
                    CareTaskValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.ExecutionDateOutsideDueWindow.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The new date must be inside the current linked routine care window.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.PastExecutionDateNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Rescheduled execution date cannot be in the past.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code);
            });

        // CareTasks_Cancel (UC-055)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CancelAsync),
            expectedOperationId: "CareTasks_Cancel",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.CancellationReasonRequired,
                    CareTaskValidationCodes.CancellationReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.CancellationReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A cancellation reason is required when cancelling a care task.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
            });

        // CareTasks_GetPhoto (UC-057/058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetPhotoAsync),
            expectedOperationId: "CareTasks_GetPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TaskIdRequired,
                    CareTaskValidationCodes.PhotoIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task or completion photo was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage encountered an I/O fault or temporary outage while opening the photo stream.");
            });

        // CareTasks_Start (UC-057)
        ForAction<CareTasksController>(
            nameof(CareTasksController.StartAsync),
            expectedOperationId: "CareTasks_Start",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot transition to InProgress from its current status.");
            });

        // CareTasks_UploadPhoto (UC-057/058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UploadPhotoAsync),
            expectedOperationId: "CareTasks_UploadPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status403Forbidden,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.OnlyWorkerCanReportCompletion.Code);
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TaskIdRequired,
                    CareTaskValidationCodes.FileSourceRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code,
                    CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code,
                    CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code,
                    CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code,
                    CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code,
                    CareTaskErrors.PhotoAttachment.DecodeFailed.Code,
                    CareTaskErrors.PhotoAttachment.DecodeTimeout.Code,
                    CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.PhotoAttachment.UploadInProgress.Code,
                    CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code);
                mapping.AddOperationError(
                    StatusCodes.Status410Gone,
                    CareTaskErrors.PhotoAttachment.LeaseExpired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The upload reservation lease or idempotency window has expired.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    ApiErrorCodes.InvalidInput,
                    ErrorPayloadLocation.ErrorCode,
                    "The multipart upload request exceeds the 12 MiB maximum allowed envelope size.");
                mapping.AddOperationError(
                    StatusCodes.Status422UnprocessableEntity,
                    CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The replayed idempotency key payload SHA-256 hash does not match the committed upload.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    StorageErrors.DailyIngestionCeilingExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Admitting the upload would exceed the 2 GiB UTC daily storage ingestion ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    StorageErrors.LockFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Acquiring a distributed storage accounting lock failed unexpectedly.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    StorageErrors.IngressBusy.Code,
                    StorageErrors.DecoderBusy.Code,
                    StorageErrors.BlobUnavailable.Code,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    StorageErrors.LockTimeout.Code,
                    StorageErrors.LockCancelled.Code,
                    StorageErrors.DatabaseUnavailable.Code,
                    StorageErrors.CommitAmbiguous.Code);
                mapping.AddOperationError(
                    StatusCodes.Status507InsufficientStorage,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Logical storage volume capacity ceiling has been exceeded.");
            });

        // CareTasks_Complete (UC-057)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CompleteAsync),
            expectedOperationId: "CareTasks_Complete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status403Forbidden,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.OnlyWorkerCanReportCompletion.Code);
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.PhotoAttachmentIdsRequired,
                    CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit,
                    CareTaskValidationCodes.CompletionNotesMaxLength,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CompletionReportRequired.Code,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot report completion from its current status.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage is temporarily unavailable while verifying photo existence.");
            });

        // CareTasks_Rework (UC-058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.ReworkAsync),
            expectedOperationId: "CareTasks_Rework",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.ReworkReasonRequired,
                    CareTaskValidationCodes.ReworkReasonMaxLength,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.ReworkReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A rework reason is required when requesting care task rework.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot be sent for rework from its current status.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    WorkerPortalErrors.ProjectionUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The updated worker completion history cannot be published. The rework transaction is rolled back.");
            });

        // CareTasks_Verify (UC-058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.VerifyAsync),
            expectedOperationId: "CareTasks_Verify",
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
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    CareTaskValidationCodes.ResourceVerificationsItemInvalid,
                    CareTaskValidationCodes.TotalLaborCostInvalid,
                    CareTaskValidationCodes.ActualVerifiedDateFutureDate);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.InvalidResourceQuantity.Code,
                    CareTaskErrors.VerificationDateOutOfRange.Code,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.DuplicateAssignment.Code,
                    CareTaskErrors.ToolQuantityMismatch.Code,
                    InventoryItemErrors.InsufficientSourcePool.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot be verified from its current status.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NextOccurrenceDateOutOfRange.Code);
            });
    }
}
