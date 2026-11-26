using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterWorkerPortal()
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

        // W1: WorkerPortal_Bootstrap
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.BootstrapAsync),
            expectedOperationId: "WorkerPortal_Bootstrap",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.InvitationRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Uniform failure when invitation token is missing, malformed, unknown, revoked, or expired.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "C2 bootstrap rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // W2: WorkerPortal_JoinTask
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.JoinTaskAsync),
            expectedOperationId: "WorkerPortal_JoinTask",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.NameRequired,
                    WorkerPortalValidationCodes.NameMaxLength,
                    WorkerPortalValidationCodes.PhoneNumberRequired,
                    WorkerPortalValidationCodes.PhoneNumberMaxLength,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerJoin SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Requested task ID does not match the WorkerJoin token scope.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.JoinIntentMismatch.Code,
                    WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code);
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit or 2+1 public rejoin slot ceiling exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // W3: WorkerPortal_CreateRejoinRequest
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.CreateRejoinRequestAsync),
            expectedOperationId: "WorkerPortal_CreateRejoinRequest",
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
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.NameRequired,
                    WorkerPortalValidationCodes.NameMaxLength,
                    WorkerPortalValidationCodes.PhoneNumberRequired,
                    WorkerPortalValidationCodes.PhoneNumberMaxLength,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerJoin SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Requested task ID does not match the WorkerJoin token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    WorkerPortalErrors.JoinIntentMismatch.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Join/rejoin attempt conflicts with an earlier intent on the same bootstrap session.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Rate limit or 2+1 public rejoin slot ceiling exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // W4: WorkerPortal_GetRejoinRequestStatus
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetRejoinRequestStatusAsync),
            expectedOperationId: "WorkerPortal_GetRejoinRequestStatus",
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
                    WorkerPortalValidationCodes.RequestIdRequired,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerRecovery SQL credential is invalid, expired, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.RequestNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Recovery polling rate limit exceeded.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Distributed rate limiting authority is unavailable.");
            });

        // W5: WorkerPortal_RedeemRejoinRequest
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.RedeemRejoinRequestAsync),
            expectedOperationId: "WorkerPortal_RedeemRejoinRequest",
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
                    WorkerPortalValidationCodes.RequestIdRequired,
                    WorkerPortalValidationCodes.BodyNotAllowed,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerRecovery SQL credential is invalid, expired, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.RequestNotFound.Code,
                    WorkerErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RejoinNotReady.Code,
                    WorkerPortalErrors.RejoinDenied.Code,
                    WorkerPortalErrors.RequestExpired.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Recovery redemption rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // W6: WorkerPortal_GetTaskDetail
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetTaskDetailAsync),
            expectedOperationId: "WorkerPortal_GetTaskDetail",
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
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code);
            });

        // W7: WorkerPortal_GetProgressUpdates
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetProgressUpdatesAsync),
            expectedOperationId: "WorkerPortal_GetProgressUpdates",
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
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalValidationCodes.PageWindowExceeded,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code);
            });

        // W8: WorkerPortal_CreateProgressUpdate
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.CreateProgressUpdateAsync),
            expectedOperationId: "WorkerPortal_CreateProgressUpdate",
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
                    WorkerPortalValidationCodes.NoteRequired,
                    WorkerPortalValidationCodes.NoteMaxLength,
                    WorkerPortalValidationCodes.IssueFlagRequired,
                    WorkerPortalValidationCodes.IssueFlagInvalid,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task is no longer in Scheduled or InProgress status.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker progress write rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code);
            });

        // W9: WorkerPortal_GetResources
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetResourcesAsync),
            expectedOperationId: "WorkerPortal_GetResources",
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
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalValidationCodes.PageWindowExceeded,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code);
            });

        // W10: WorkerPortal_GetTargetPlants
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetTargetPlantsAsync),
            expectedOperationId: "WorkerPortal_GetTargetPlants",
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
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalValidationCodes.PageWindowExceeded,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code);
            });

        // W11: WorkerPortal_UploadPhoto
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.UploadPhotoAsync),
            expectedOperationId: "WorkerPortal_UploadPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    CareTaskValidationCodes.FileSourceRequired,
                    WorkerPortalApiErrorCodes.UnknownField);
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
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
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
                mapping.AddOperationErrors(
                    StatusCodes.Status429TooManyRequests,
                    ErrorPayloadLocation.ErrorCode,
                    "Common.TooManyRequests",
                    StorageErrors.DailyIngestionCeilingExceeded.Code);
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    StorageErrors.LockFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Acquiring a distributed storage accounting lock failed unexpectedly.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.SecurityStateUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code,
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

        // W12: WorkerPortal_GetPhoto
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetPhotoAsync),
            expectedOperationId: "WorkerPortal_GetPhoto",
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
                    WorkerPortalValidationCodes.PhotoIdRequired,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task or completion photo was not found or is not accessible to the WorkerTask session.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker photo download rate limit or concurrent download lease limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    StorageErrors.BlobUnavailable.Code,
                    WorkerPortalErrors.SecurityStateUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W13: WorkerPortal_CompleteTask
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.CompleteTaskAsync),
            expectedOperationId: "WorkerPortal_CompleteTask",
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
                    CareTaskValidationCodes.PhotoAttachmentIdsRequired,
                    CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit,
                    WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem,
                    WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate,
                    CareTaskValidationCodes.CompletionNotesMaxLength,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.DuplicateField,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CompletionReportRequired.Code,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot transition to Completed from its current status.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    "Common.InvalidInput",
                    ErrorPayloadLocation.ErrorCode,
                    "The request payload exceeds the 16 KiB size ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker completion write rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.SecurityStateUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.CommitAmbiguous.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code,
                    StorageErrors.BlobUnavailable.Code);
            });

        // W14: WorkerPortal_GetCompletionHistory
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetCompletionHistoryAsync),
            expectedOperationId: "WorkerPortal_GetCompletionHistory",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalValidationCodes.HistoryRowVersionRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W15: WorkerPortal_GetCurrentCompletion
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetCurrentCompletionAsync),
            expectedOperationId: "WorkerPortal_GetCurrentCompletion",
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
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not match the WorkerTask token scope.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W16: WorkerPortal_GetCurrentCompletionPhotos
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetCurrentCompletionPhotosAsync),
            expectedOperationId: "WorkerPortal_GetCurrentCompletionPhotos",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.CompletionRecordNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W17: WorkerPortal_GetCurrentCompletionTextChunks
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetCurrentCompletionTextChunksAsync),
            expectedOperationId: "WorkerPortal_GetCurrentCompletionTextChunks",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.CompletionTextFieldInvalid,
                    WorkerPortalValidationCodes.HistoryRowVersionRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.CompletionRecordNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W18: WorkerPortal_GetHistoryCompletionPhotos
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetHistoryCompletionPhotosAsync),
            expectedOperationId: "WorkerPortal_GetHistoryCompletionPhotos",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.HistoryOrdinalInvalid,
                    WorkerPortalValidationCodes.HistoryRowVersionRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.CompletionRecordNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });

        // W19: WorkerPortal_GetHistoryCompletionTextChunks
        ForAction<WorkerPortalController>(
            nameof(WorkerPortalController.GetHistoryCompletionTextChunksAsync),
            expectedOperationId: "WorkerPortal_GetHistoryCompletionTextChunks",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ApiErrorCodes.InvalidInputType,
                    WorkerPortalValidationCodes.TaskIdRequired,
                    WorkerPortalValidationCodes.HistoryOrdinalInvalid,
                    WorkerPortalValidationCodes.CompletionTextFieldInvalid,
                    WorkerPortalValidationCodes.HistoryRowVersionRequired,
                    WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
                    WorkerPortalValidationCodes.PageNumberOutOfRange,
                    WorkerPortalValidationCodes.PageSizeOutOfRange,
                    WorkerPortalApiErrorCodes.UnknownField);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    WorkerPortalErrors.CredentialRejected.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "WorkerTask SQL credential is invalid, expired, revoked, or invalidated.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    WorkerPortalErrors.CompletionRecordNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    "Common.TooManyRequests",
                    ErrorPayloadLocation.ErrorCode,
                    "Worker operational read rate limit exceeded.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    WorkerPortalErrors.RateLimitUnavailable.Code,
                    WorkerPortalErrors.CoordinationUnavailable.Code,
                    WorkerPortalErrors.ProjectionUnavailable.Code);
            });
    }
}
