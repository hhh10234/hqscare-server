using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateCareTasksOracle() => new()
    {
        ["CareTasks_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetPagedAsync),
            OperationId = "CareTasks_GetPaged",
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
                    (CareTaskValidationCodes.MemberOrchardIdRequired, "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (CareTaskValidationCodes.StatusInvalidValue, "validationErrorItem"),
                    (CareTaskValidationCodes.TaskTypeInvalidValue, "validationErrorItem"),
                    (CareTaskValidationCodes.FromDateGreaterThanToDate, "validationErrorItem")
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

        ["CareTasks_GetProgressUpdates"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetProgressUpdatesAsync),
            OperationId = "CareTasks_GetProgressUpdates",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ]
            }
        },

        ["CareTasks_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetByIdAsync),
            OperationId = "CareTasks_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ]
            }
        },

        ["CareTasks_CreateRoutine"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CreateRoutineAsync),
            OperationId = "CareTasks_CreateRoutine",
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
                    (CareTaskValidationCodes.TargetScopeInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.CropSeasonIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.CropSeasonStageIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetZoneIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetRowIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetPlantIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.PastExecutionDateNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.ExecutionDateOutsideDueWindow.Code, "errorCode"),
                    (CareTaskErrors.InvalidStructuralAdjustmentInterval.Code, "errorCode"),
                    (CareTaskErrors.AmbiguousCarePlanAdjustment.Code, "errorCode")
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
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.StageNotFound.Code, "errorCode"),
                    (CropSeasonErrors.CareActionNotFound.Code, "errorCode"),
                    (ZoneErrors.NotFoundCode, "errorCode"),
                    (PlantingRowErrors.NotFoundCode, "errorCode"),
                    (PlantErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (CareTaskErrors.CropSeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode"),
                    (CareTaskErrors.ExpectedCareTaskAlreadyExists.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_Schedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ScheduleAsync),
            OperationId = "CareTasks_Schedule",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetScopeInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetZoneIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetRowIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetPlantIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem"),
                    (CareTaskErrors.ExecutionDateOutsideDueWindow.Code, "errorCode"),
                    (CareTaskErrors.PastExecutionDateNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.InvalidResourceQuantity.Code, "errorCode"),
                    (CareTaskErrors.InvalidStructuralAdjustmentInterval.Code, "errorCode"),
                    (CareTaskErrors.AmbiguousCarePlanAdjustment.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode"),
                    (ZoneErrors.NotFoundCode, "errorCode"),
                    (PlantingRowErrors.NotFoundCode, "errorCode"),
                    (PlantErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["CareTasks_UpdateDetails"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UpdateDetailsAsync),
            OperationId = "CareTasks_UpdateDetails",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.DetailsLockedAfterStart.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_UpdateNotes"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UpdateNotesAsync),
            OperationId = "CareTasks_UpdateNotes",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_Reschedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RescheduleAsync),
            OperationId = "CareTasks_Reschedule",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.NewExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (CareTaskErrors.ExecutionDateOutsideDueWindow.Code, "errorCode"),
                    (CareTaskErrors.PastExecutionDateNotAllowed.Code, "errorCode")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CancelAsync),
            OperationId = "CareTasks_Cancel",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.CancellationReasonRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.CancellationReasonTooLong, "validationErrorItem"),
                    (CareTaskErrors.CancellationReasonRequired.Code, "errorCode")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetPhotoAsync),
            OperationId = "CareTasks_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoIdRequired, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },

        ["CareTasks_Start"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.StartAsync),
            OperationId = "CareTasks_Start",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UploadPhotoAsync),
            OperationId = "CareTasks_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.FileSourceRequired, "validationErrorItem"),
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
                    (CareTaskErrors.OnlyWorkerCanReportCompletion.Code, "errorCode"),
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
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

        ["CareTasks_Complete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CompleteAsync),
            OperationId = "CareTasks_Complete",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit, "validationErrorItem"),
                    (CareTaskValidationCodes.CompletionNotesMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskErrors.CompletionReportRequired.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    (CareTaskErrors.OnlyWorkerCanReportCompletion.Code, "errorCode"),
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },

        ["CareTasks_Rework"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ReworkAsync),
            OperationId = "CareTasks_Rework",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReworkReasonRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReworkReasonMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskErrors.ReworkReasonRequired.Code, "errorCode")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [503] = [(WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")]
            }
        },

        ["CareTasks_Verify"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.VerifyAsync),
            OperationId = "CareTasks_Verify",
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
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskValidationCodes.ResourceVerificationsItemInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TotalLaborCostInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ActualVerifiedDateFutureDate, "validationErrorItem"),
                    (CareTaskErrors.InvalidResourceQuantity.Code, "errorCode"),
                    ("CareTask.VerificationDateOutOfRange", "errorCode"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.DuplicateAssignment.Code, "errorCode"),
                    (CareTaskErrors.ToolQuantityMismatch.Code, "errorCode"),
                    (InventoryItemErrors.InsufficientSourcePool.Code, "errorCode")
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
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    ("CareTask.NextOccurrenceDateOutOfRange", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_GetExecutedTasks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetExecutedTasksAsync),
            OperationId = "CareTasks_GetExecutedTasks",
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
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Status.InvalidValue", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("CareTask.FromDate.OutOfRange", "validationErrorItem"),
                    ("CareTask.ToDate.OutOfRange", "validationErrorItem"),
                    ("CareTask.FromDate.GreaterThanToDate", "validationErrorItem")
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

        ["CareTasks_GetLaborCost"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetLaborCostAsync),
            OperationId = "CareTasks_GetLaborCost",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Id.Required", "validationErrorItem")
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
                    ("CareTask.NotFound", "errorCode")
                ]
            }
        },

        ["CareTasks_RecordLaborCost"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RecordLaborCostAsync),
            OperationId = "CareTasks_RecordLaborCost",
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
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Id.Required", "validationErrorItem"),
                    ("CareTask.RowVersion.Required", "validationErrorItem"),
                    ("CareTask.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CareTask.TotalLaborCost.Required", "validationErrorItem"),
                    ("CareTask.TotalLaborCost.OutOfRange", "validationErrorItem"),
                    ("CareTask.LaborCostNote.TooLong", "validationErrorItem"),
                    ("CareTask.CorrectionReason.TooLong", "validationErrorItem"),
                    ("CareTask.LaborCostCorrectionReasonRequired", "errorCode"),
                    ("CareTask.LaborCostUnchanged", "errorCode"),
                    ("CareTask.InvalidLaborCost", "errorCode")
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
                    ("CareTask.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("CareTask.LaborCostNotAllowed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["CareTasks_CreateOrReturnWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CreateOrReturnWorkerInvitationAsync),
            OperationId = "CareTasks_CreateOrReturnWorkerInvitation",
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
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvitationNotAllowed.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["CareTasks_GetWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetWorkerInvitationAsync),
            OperationId = "CareTasks_GetWorkerInvitation",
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
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.InvitationNotFound.Code, "errorCode")],
                [503] = [(WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode")]
            }
        },

        ["CareTasks_RevokeWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RevokeWorkerInvitationAsync),
            OperationId = "CareTasks_RevokeWorkerInvitation",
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
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },

        ["CareTasks_GetWorkerRejoinRequests"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetWorkerRejoinRequestsAsync),
            OperationId = "CareTasks_GetWorkerRejoinRequests",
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
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] = [(WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode")]
            }
        },

        ["CareTasks_ApproveWorkerRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ApproveWorkerRejoinRequestAsync),
            OperationId = "CareTasks_ApproveWorkerRejoinRequest",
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
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.SelectedWorkerIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode"),
                    (WorkerErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.TaskAlreadyAssigned.Code, "errorCode"),
                    (WorkerPortalErrors.RequestNotPending.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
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

        ["CareTasks_DenyWorkerRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.DenyWorkerRejoinRequestAsync),
            OperationId = "CareTasks_DenyWorkerRejoinRequest",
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
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.RequestNotPending.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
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

        ["CareTasks_ReserveWorkerRejoinAdmission"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ReserveWorkerRejoinAdmissionAsync),
            OperationId = "CareTasks_ReserveWorkerRejoinAdmission",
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
                    (WorkerPortalValidationCodes.AdmissionReceiptIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.AdmissionReceiptIdTooLong, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionReceiptUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionSeatBusy.Code, "errorCode")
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
    };
}
