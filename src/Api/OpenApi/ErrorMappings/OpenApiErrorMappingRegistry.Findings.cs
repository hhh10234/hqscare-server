using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterFindings()
    {
        ForAction<FindingsController>(nameof(FindingsController.CorrectAsync), "Findings_Correct", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.OrchardIdInvalid, CommonValidationCodes.FindingIdInvalid,
                FindingValidationCodes.RowVersionInvalidFormat, FindingValidationCodes.ChangeReasonInvalid,
                FindingValidationCodes.DescriptionRequired, FindingValidationCodes.NotesTooLong);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, FindingErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, FindingErrors.AlreadyResolved.Code,
                FindingErrors.AlreadyCancelled.Code);
        });

        ForAction<FindingsController>(nameof(FindingsController.CancelAsync), "Findings_Cancel", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.OrchardIdInvalid, CommonValidationCodes.FindingIdInvalid,
                FindingValidationCodes.RowVersionInvalidFormat, FindingValidationCodes.ChangeReasonInvalid);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, FindingErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, FindingErrors.AlreadyResolved.Code,
                FindingErrors.AlreadyCancelled.Code, FindingErrors.CancelHasTasks.Code);
        });

        // Findings_Create (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.CreateAsync),
            expectedOperationId: "Findings_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    FindingValidationCodes.RecordedDateRequired,
                    FindingValidationCodes.RecordedDateFutureDateNotAllowed,
                    FindingValidationCodes.ScopeRequired,
                    FindingValidationCodes.ScopeInvalid,
                    FindingValidationCodes.AffectedScopeInvalidTarget,
                    FindingValidationCodes.AffectedZoneIdInvalid,
                    FindingValidationCodes.AffectedRowIdInvalid,
                    FindingValidationCodes.AffectedPlantIdInvalid,
                    FindingValidationCodes.InspectionResultIdInvalid,
                    FindingValidationCodes.DescriptionRequired,
                    FindingValidationCodes.DescriptionTooLong,
                    FindingValidationCodes.NotesTooLong);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    FindingErrors.InvalidScope.Code,
                    FindingErrors.ObservationRequired.Code,
                    FindingErrors.CrossOrchardTarget.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InspectionResultErrors.NotFoundCode);
            });

        // Findings_GetPaged (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.GetPagedAsync),
            expectedOperationId: "Findings_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    FindingValidationCodes.StatusInvalid,
                    FindingValidationCodes.StatusFilterConflicting,
                    FindingValidationCodes.ScopeInvalid,
                    FindingValidationCodes.DateRangeInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // Findings_GetById (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.GetByIdAsync),
            expectedOperationId: "Findings_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
            });

        // Findings_AddObservation (UC-065)
        ForAction<FindingsController>(
            nameof(FindingsController.AddObservationAsync),
            expectedOperationId: "Findings_AddObservation",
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
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    FindingValidationCodes.ObservationDateRequired,
                    FindingValidationCodes.ObservationDateFutureDateNotAllowed,
                    FindingValidationCodes.ObservationRequired,
                    FindingValidationCodes.ObservationTooLong,
                    FindingValidationCodes.RowVersionRequired,
                    FindingValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    FindingErrors.ObservationRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Observation text is required.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot be modified.");
            });

        // Findings_Resolve (UC-065)
        ForAction<FindingsController>(
            nameof(FindingsController.ResolveAsync),
            expectedOperationId: "Findings_Resolve",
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
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    FindingValidationCodes.ResolvedDateRequired,
                    FindingValidationCodes.ResolvedDateFutureDateNotAllowed,
                    FindingValidationCodes.ObservationTooLong,
                    FindingValidationCodes.RowVersionRequired,
                    FindingValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot be modified.");
            });

        // Findings_CreateCorrectiveTask (UC-066)
        ForAction<FindingsController>(
            nameof(FindingsController.CreateCorrectiveTaskAsync),
            expectedOperationId: "Findings_CreateCorrectiveTask",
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
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionDatePastDateNotAllowed,
                    CareTaskValidationCodes.TreatmentRequired,
                    CareTaskValidationCodes.TreatmentTooLong,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.FindingRowVersionRequired,
                    CareTaskValidationCodes.FindingRowVersionInvalidFormat,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.TreatmentRequired.Code,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.InvalidPlannedQuantity.Code,
                    CareTaskErrors.InvalidResourceQuantity.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot create a corrective care task.");
            });

        // Findings_UploadPhoto (UC-064 / Issue #68)
        ForAction<FindingsController>(
            nameof(FindingsController.UploadPhotoAsync),
            expectedOperationId: "Findings_UploadPhoto",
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
                    FindingValidationCodes.OrchardIdRequired,
                    FindingValidationCodes.FindingIdRequired,
                    FindingValidationCodes.PhotoFileRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    FindingErrors.TooManyPhotos.Code,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code,
                    CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code,
                    CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code,
                    CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code,
                    CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code,
                    CareTaskErrors.PhotoAttachment.DecodeFailed.Code,
                    CareTaskErrors.PhotoAttachment.DecodeTimeout.Code,
                    CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    FindingErrors.AlreadyResolved.Code,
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

        // Findings_GetPhoto (UC-064 / Issue #68)
        ForAction<FindingsController>(
            nameof(FindingsController.GetPhotoAsync),
            expectedOperationId: "Findings_GetPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    FindingValidationCodes.OrchardIdRequired,
                    FindingValidationCodes.FindingIdRequired,
                    FindingValidationCodes.PhotoIdRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode,
                    FindingErrors.PhotoNotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage encountered an I/O fault or temporary outage while opening the finding photo stream.");
            });
    }
}
