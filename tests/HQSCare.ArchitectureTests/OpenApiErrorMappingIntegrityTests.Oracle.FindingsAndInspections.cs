using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Features.Findings.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateFindingsAndInspectionsOracle() => new()
    {
        ["Inspections_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.CorrectAsync),
            OperationId = "Inspections_Correct",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InspectionId.Invalid", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Inspection.Date.Required", "validationErrorItem"),
                    ("Inspection.FutureDateNotAllowed", "errorCode"),
                    ("Inspection.InvalidScope", "errorCode"),
                    ("Inspection.Notes.TooLong", "validationErrorItem"),
                    ("Inspection.PlannedCareActionId.Invalid", "validationErrorItem"),
                    ("Inspection.Reason.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Required", "validationErrorItem"),
                    ("Inspection.RowVersion.Invalid", "validationErrorItem"),
                    ("Inspection.Scope.Invalid", "validationErrorItem"),
                    ("Inspection.Scope.Required", "validationErrorItem"),
                    ("Inspection.TargetPlantId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetRowId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetScope.InvalidTarget", "validationErrorItem"),
                    ("Inspection.TargetZoneId.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CareAction.NotFound", "errorCode"),
                    ("Inspection.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Plant.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Inspection.LinkedFieldsLocked", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["Inspections_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.CreateAsync),
            OperationId = "Inspections_Create",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Inspection.Date.Required", "validationErrorItem"),
                    ("Inspection.Scope.Required", "validationErrorItem"),
                    ("Inspection.Scope.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Required", "validationErrorItem"),
                    ("Inspection.Result.Invalid", "validationErrorItem"),
                    ("Inspection.TargetScope.InvalidTarget", "validationErrorItem"),
                    ("Inspection.TargetZoneId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetRowId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetPlantId.Invalid", "validationErrorItem"),
                    ("Inspection.PlannedCareActionId.Invalid", "validationErrorItem"),
                    ("Inspection.Notes.TooLong", "validationErrorItem"),
                    ("Inspection.FutureDateNotAllowed", "errorCode"),
                    ("Inspection.InvalidScope", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("Plant.NotFound", "errorCode"),
                    ("CareAction.NotFound", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Inspections_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.GetPagedAsync),
            OperationId = "Inspections_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Inspection.Scope.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Invalid", "validationErrorItem"),
                    ("Inspection.DateRange.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["Inspections_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.GetByIdAsync),
            OperationId = "Inspections_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.InspectionId.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Inspection.NotFound", "errorCode")
                ]
            }
        },

        ["Findings_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CorrectAsync),
            OperationId = "Findings_Correct",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Finding.Description.Required", "validationErrorItem"),
                    ("Finding.Notes.TooLong", "validationErrorItem"),
                    ("Finding.Reason.Invalid", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Finding.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyCancelled", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["Findings_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CancelAsync),
            OperationId = "Findings_Cancel",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Finding.Reason.Invalid", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Finding.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyCancelled", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode"),
                    ("Finding.CancelHasTasks", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["Findings_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CreateAsync),
            OperationId = "Findings_Create",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Finding.RecordedDate.Required", "validationErrorItem"),
                    ("Finding.RecordedDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Scope.Required", "validationErrorItem"),
                    ("Finding.Scope.Invalid", "validationErrorItem"),
                    ("Finding.AffectedScope.InvalidTarget", "validationErrorItem"),
                    ("Finding.AffectedZoneId.Invalid", "validationErrorItem"),
                    ("Finding.AffectedRowId.Invalid", "validationErrorItem"),
                    ("Finding.AffectedPlantId.Invalid", "validationErrorItem"),
                    ("Finding.InspectionResultId.Invalid", "validationErrorItem"),
                    ("Finding.Description.Required", "validationErrorItem"),
                    ("Finding.Description.TooLong", "validationErrorItem"),
                    ("Finding.Notes.TooLong", "validationErrorItem"),
                    ("Finding.InvalidScope", "errorCode"),
                    ("Finding.ObservationRequired", "errorCode"),
                    ("Finding.CrossOrchardTarget", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("Plant.NotFound", "errorCode"),
                    ("Inspection.NotFound", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Findings_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetPagedAsync),
            OperationId = "Findings_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Finding.Status.Invalid", "validationErrorItem"),
                    ("Finding.StatusFilter.Conflicting", "validationErrorItem"),
                    ("Finding.Scope.Invalid", "validationErrorItem"),
                    ("Finding.DateRange.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["Findings_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetByIdAsync),
            OperationId = "Findings_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ]
            }
        },

        ["Findings_AddObservation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.AddObservationAsync),
            OperationId = "Findings_AddObservation",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Finding.ObservationDate.Required", "validationErrorItem"),
                    ("Finding.ObservationDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Observation.Required", "validationErrorItem"),
                    ("Finding.Observation.TooLong", "validationErrorItem"),
                    ("Finding.RowVersion.Required", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Finding.ObservationRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Findings_Resolve"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.ResolveAsync),
            OperationId = "Findings_Resolve",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Finding.ResolvedDate.Required", "validationErrorItem"),
                    ("Finding.ResolvedDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Observation.TooLong", "validationErrorItem"),
                    ("Finding.RowVersion.Required", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Findings_CreateCorrectiveTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CreateCorrectiveTaskAsync),
            OperationId = "Findings_CreateCorrectiveTask",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("CareTask.ExecutionDate.Required", "validationErrorItem"),
                    ("CareTask.ExecutionDate.PastDateNotAllowed", "validationErrorItem"),
                    ("CareTask.Treatment.Required", "validationErrorItem"),
                    ("CareTask.Treatment.TooLong", "validationErrorItem"),
                    ("CareTask.WorkInstructions.TooLong", "validationErrorItem"),
                    ("CareTask.Notes.TooLong", "validationErrorItem"),
                    ("CareTask.FindingRowVersion.Required", "validationErrorItem"),
                    ("CareTask.FindingRowVersion.InvalidFormat", "validationErrorItem"),
                    ("CareTask.PlannedResources.DuplicateItem", "validationErrorItem"),
                    ("CareTask.PlannedResources.ElementRequired", "validationErrorItem"),
                    ("CareTask.PlannedResources.ItemIdRequired", "validationErrorItem"),
                    ("CareTask.PlannedResources.InvalidQuantity", "validationErrorItem"),
                    ("CareTask.TreatmentRequired", "errorCode"),
                    ("CareTask.CrossOrchardTarget", "errorCode"),
                    ("CareTask.InvalidPlannedQuantity", "errorCode"),
                    ("CareTask.InvalidResourceQuantity", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Findings_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.UploadPhotoAsync),
            OperationId = "Findings_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (FindingValidationCodes.OrchardIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.FindingIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.PhotoFileRequired, "validationErrorItem"),
                    (FindingErrors.TooManyPhotos.Code, "errorCode"),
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
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (FindingErrors.AlreadyResolved.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UploadInProgress.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code, "errorCode")
                ],
                [410] =
                [
                    (CareTaskErrors.PhotoAttachment.LeaseExpired.Code, "errorCode")
                ],
                [413] =
                [
                    (ApiErrorCodes.InvalidInput, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [422] =
                [
                    (CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, "errorCode")
                ],
                [429] =
                [
                    (StorageErrors.DailyIngestionCeilingExceeded.Code, "errorCode")
                ],
                [500] =
                [
                    (StorageErrors.LockFailed.Code, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.IngressBusy.Code, "errorCode"),
                    (StorageErrors.DecoderBusy.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode"),
                    (StorageErrors.LockTimeout.Code, "errorCode"),
                    (StorageErrors.LockCancelled.Code, "errorCode"),
                    (StorageErrors.DatabaseUnavailable.Code, "errorCode"),
                    (StorageErrors.CommitAmbiguous.Code, "errorCode")
                ],
                [507] =
                [
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode")
                ]
            }
        },

        ["Findings_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetPhotoAsync),
            OperationId = "Findings_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (FindingValidationCodes.OrchardIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.FindingIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.PhotoIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.PhotoNotFoundCode, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },
    };
}
