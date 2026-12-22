using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateWorkerPortalOracle() => new()
    {
        ["WorkerPortal_Bootstrap"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.BootstrapAsync),
            OperationId = "WorkerPortal_Bootstrap",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [(WorkerPortalErrors.InvitationRejected.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_JoinTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.JoinTaskAsync),
            OperationId = "WorkerPortal_JoinTask",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberMaxLength, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    (WorkerPortalErrors.JoinIntentMismatch.Code, "errorCode"),
                    (WorkerPortalErrors.TaskAlreadyAssigned.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code, "errorCode")
                ],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_CreateRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CreateRejoinRequestAsync),
            OperationId = "WorkerPortal_CreateRejoinRequest",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberMaxLength, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [(WorkerPortalErrors.JoinIntentMismatch.Code, "errorCode"), (WorkerPortalErrors.TaskAlreadyAssigned.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetRejoinRequestStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetRejoinRequestStatusAsync),
            OperationId = "WorkerPortal_GetRejoinRequestStatus",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.RequestNotFound.Code, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] = [(WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode")]
            }
        },

        ["WorkerPortal_RedeemRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.RedeemRejoinRequestAsync),
            OperationId = "WorkerPortal_RedeemRejoinRequest",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.BodyNotAllowed, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode"),
                    (WorkerErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (WorkerPortalErrors.TaskAlreadyAssigned.Code, "errorCode"),
                    (WorkerPortalErrors.RejoinNotReady.Code, "errorCode"),
                    (WorkerPortalErrors.RejoinDenied.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
                ],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetTaskDetail"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetTaskDetailAsync),
            OperationId = "WorkerPortal_GetTaskDetail",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetProgressUpdates"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetProgressUpdatesAsync),
            OperationId = "WorkerPortal_GetProgressUpdates",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_CreateProgressUpdate"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CreateProgressUpdateAsync),
            OperationId = "WorkerPortal_CreateProgressUpdate",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NoteRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NoteMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.IssueFlagRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.IssueFlagInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetResources"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetResourcesAsync),
            OperationId = "WorkerPortal_GetResources",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetTargetPlants"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetTargetPlantsAsync),
            OperationId = "WorkerPortal_GetTargetPlants",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.UploadPhotoAsync),
            OperationId = "WorkerPortal_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.FileSourceRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeFailed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeTimeout.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UploadInProgress.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code, "errorCode")
                ],
                [410] = [(CareTaskErrors.PhotoAttachment.LeaseExpired.Code, "errorCode")],
                [413] = [(ApiErrorCodes.InvalidInput, "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [422] = [(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode"), (StorageErrors.DailyIngestionCeilingExceeded.Code, "errorCode")],
                [500] = [(StorageErrors.LockFailed.Code, "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode"),
                    (StorageErrors.IngressBusy.Code, "errorCode"),
                    (StorageErrors.DecoderBusy.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode"),
                    (StorageErrors.LockTimeout.Code, "errorCode"),
                    (StorageErrors.LockCancelled.Code, "errorCode"),
                    (StorageErrors.DatabaseUnavailable.Code, "errorCode"),
                    (StorageErrors.CommitAmbiguous.Code, "errorCode")
                ],
                [507] = [(StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode")]
            }
        },

        ["WorkerPortal_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetPhotoAsync),
            OperationId = "WorkerPortal_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_CompleteTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CompleteTaskAsync),
            OperationId = "WorkerPortal_CompleteTask",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.CompletionNotesMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem"),
                    (CareTaskErrors.CompletionReportRequired.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetCompletionHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCompletionHistoryAsync),
            OperationId = "WorkerPortal_GetCompletionHistory",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetCurrentCompletion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionAsync),
            OperationId = "WorkerPortal_GetCurrentCompletion",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetCurrentCompletionPhotos"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionPhotosAsync),
            OperationId = "WorkerPortal_GetCurrentCompletionPhotos",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetCurrentCompletionTextChunks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionTextChunksAsync),
            OperationId = "WorkerPortal_GetCurrentCompletionTextChunks",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.CompletionTextFieldInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetHistoryCompletionPhotos"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetHistoryCompletionPhotosAsync),
            OperationId = "WorkerPortal_GetHistoryCompletionPhotos",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryOrdinalInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },

        ["WorkerPortal_GetHistoryCompletionTextChunks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetHistoryCompletionTextChunksAsync),
            OperationId = "WorkerPortal_GetHistoryCompletionTextChunks",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryOrdinalInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.CompletionTextFieldInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
    };
}
