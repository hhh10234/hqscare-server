using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class CareTaskValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Member orchard identifier is required.",
        Conditions = "Member orchard identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for member orchard scope in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MemberOrchardIdRequired = "CareTask.MemberOrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Care task identifier is required.",
        Conditions = "Care task identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for care task identifier in by-id queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "CareTask.Id.Required";

    [ValidationCodeMetadata(
        Description = "Page number is out of range.",
        Conditions = "Page number is less than 1 or causes integer overflow when calculating offset.",
        Distinctions = "Field-level validation error for pagination page number in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageNumberOutOfRange = "CareTask.PageNumber.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Page size is out of range.",
        Conditions = "Page size is less than 1 or greater than 100.",
        Distinctions = "Field-level validation error for pagination page size in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageSizeOutOfRange = "CareTask.PageSize.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Care task status filter is invalid.",
        Conditions = "Status value is not a valid CareTaskStatus enum member, or, on the executed care task list, is neither Completed nor Verified.",
        Distinctions = "Field-level validation error for status filter in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "CareTask.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Care task type filter is invalid.",
        Conditions = "Task type value is not a valid CareTaskType enum member.",
        Distinctions = "Field-level validation error for task type filter in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TaskTypeInvalidValue = "CareTask.TaskType.InvalidValue";

    [ValidationCodeMetadata(
        Description = "From date cannot be greater than to date.",
        Conditions = "From date filter is later than to date filter in date range criteria.",
        Distinctions = "Field-level validation error for date range coherence in care task queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateGreaterThanToDate = "CareTask.FromDate.GreaterThanToDate";

    [ValidationCodeMetadata(
        Description = "Target scope is invalid.",
        Conditions = "Target scope value is not a valid CareTaskTargetScope enum member.",
        Distinctions = "Field-level validation error for target scope in care task creation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetScopeInvalid = "CareTask.TargetScope.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Execution date is required.",
        Conditions = "Execution date field is missing or default.",
        Distinctions = "Field-level validation error for care task execution date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExecutionDateRequired = "CareTask.ExecutionDate.Required";

    [ValidationCodeMetadata(
        Description = "Execution method is invalid.",
        Conditions = "Execution method value is not a valid CareTaskExecutionMethod enum member.",
        Distinctions = "Field-level validation error for care task execution method.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExecutionMethodInvalid = "CareTask.ExecutionMethod.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Crop season identifier is required.",
        Conditions = "Crop season identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for crop season link in routine care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdRequired = "CareTask.CropSeasonId.Required";

    [ValidationCodeMetadata(
        Description = "Crop season stage identifier is required.",
        Conditions = "Crop season stage identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for crop season stage link in routine care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonStageIdRequired = "CareTask.CropSeasonStageId.Required";

    [ValidationCodeMetadata(
        Description = "Target zone identifier is required.",
        Conditions = "Target zone identifier is missing, null, or empty GUID when scope is Zone or SpecificPlants.",
        Distinctions = "Field-level validation error for target zone in scoped care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetZoneIdRequired = "CareTask.TargetZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Target row identifier is required.",
        Conditions = "Target row identifier is missing, null, or empty GUID when scope is Row.",
        Distinctions = "Field-level validation error for target row in row-scoped care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetRowIdRequired = "CareTask.TargetRowId.Required";

    [ValidationCodeMetadata(
        Description = "Target plant identifier is required.",
        Conditions = "Target plant identifier is missing, null, or empty GUID when scope is Plant.",
        Distinctions = "Field-level validation error for target plant in plant-scoped care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetPlantIdRequired = "CareTask.TargetPlantId.Required";

    [ValidationCodeMetadata(
        Description = "Specific plant identifiers are required.",
        Conditions = "Specific plant identifiers collection is null or empty when scope is SpecificPlants.",
        Distinctions = "Field-level validation error for specific plants in multi-plant care task.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SpecificPlantIdsRequired = "CareTask.SpecificPlantIds.Required";

    [ValidationCodeMetadata(
        Description = "Specific plant identifiers cannot contain duplicates.",
        Conditions = "Specific plant identifiers collection contains duplicate GUID elements.",
        Distinctions = "Field-level validation error for uniqueness in specific plants list.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SpecificPlantIdsDuplicate = "CareTask.SpecificPlantIds.DuplicateItem";

    [ValidationCodeMetadata(
        Description = "Work instructions cannot exceed 2000 characters.",
        Conditions = "Work instructions string length exceeds maximum limit of 2000 characters.",
        Distinctions = "Field-level validation error for work instructions length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string WorkInstructionsTooLong = "CareTask.WorkInstructions.TooLong";

    [ValidationCodeMetadata(
        Description = "Notes cannot exceed 1000 characters.",
        Conditions = "Notes string length exceeds maximum limit of 1000 characters.",
        Distinctions = "Field-level validation error for care task notes length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "CareTask.Notes.TooLong";

    [ValidationCodeMetadata(
        Description = "Planned resource element cannot be null.",
        Conditions = "Planned resources collection contains a null element.",
        Distinctions = "Field-level validation error for null resource element.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlannedResourcesElementRequired = "CareTask.PlannedResources.ElementRequired";

    [ValidationCodeMetadata(
        Description = "Inventory item identifier is required for planned resource.",
        Conditions = "Inventory item identifier is missing, null, or empty GUID in planned resource.",
        Distinctions = "Field-level validation error for inventory item reference in planned resource.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlannedResourcesItemIdRequired = "CareTask.PlannedResources.ItemIdRequired";

    [ValidationCodeMetadata(
        Description = "Planned resource quantity must be greater than zero.",
        Conditions = "Planned resource quantity is less than or equal to zero.",
        Distinctions = "Field-level validation error for positive planned resource quantity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlannedResourcesInvalidQuantity = "CareTask.PlannedResources.InvalidQuantity";

    [ValidationCodeMetadata(
        Description = "Duplicate inventory item in planned resources.",
        Conditions = "Planned resources collection contains duplicate inventory item identifiers.",
        Distinctions = "Field-level validation error for unique inventory item allocation in planned resources.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlannedResourcesDuplicateItem = "CareTask.PlannedResources.DuplicateItem";

    [ValidationCodeMetadata(
        Description = "Row version concurrency token is required.",
        Conditions = "Row version is missing, null, empty, or whitespace when mutating a care task.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "CareTask.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version must be a valid base64 string decoding to 8 bytes.",
        Conditions = "Row version is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for malformed row version concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalid = "CareTask.RowVersion.Invalid";

    [ValidationCodeMetadata(
        Description = "New execution date is required.",
        Conditions = "New execution date field is missing or default when rescheduling a care task.",
        Distinctions = "Field-level validation error for rescheduled execution date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewExecutionDateRequired = "CareTask.NewExecutionDate.Required";

    [ValidationCodeMetadata(
        Description = "Reschedule reason cannot exceed 1000 characters.",
        Conditions = "Reschedule reason string length exceeds maximum limit of 1000 characters.",
        Distinctions = "Field-level validation error for reschedule reason length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "CareTask.Reason.TooLong";

    [ValidationCodeMetadata(
        Description = "Cancellation reason is required.",
        Conditions = "Cancellation reason is missing, null, empty, or whitespace when cancelling a care task.",
        Distinctions = "Field-level validation error for mandatory cancellation reason per GBR-61.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CancellationReasonRequired = "CareTask.CancellationReason.Required";

    [ValidationCodeMetadata(
        Description = "Cancellation reason cannot exceed 500 characters.",
        Conditions = "Cancellation reason string length exceeds maximum limit of 500 characters.",
        Distinctions = "Field-level validation error for cancellation reason length per GBR-61.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CancellationReasonTooLong = "CareTask.CancellationReason.TooLong";

    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is an empty GUID.",
        Distinctions = "The route orchard identifier is an empty GUID.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "CareTask.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Total labor cost is required.",
        Conditions = "totalLaborCost is missing or null.",
        Distinctions = "Total labor cost is mandatory; zero is permitted.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TotalLaborCostRequired = "CareTask.TotalLaborCost.Required";

    [ValidationCodeMetadata(
        Description = "Total labor cost is out of range.",
        Conditions = "totalLaborCost is negative, above 9999999999999999.99, or has more than two decimal places.",
        Distinctions = "Zero is valid; the value is never rounded.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TotalLaborCostOutOfRange = "CareTask.TotalLaborCost.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Labor cost note exceeds maximum length.",
        Conditions = "laborCostNote exceeds 500 characters after trimming.",
        Distinctions = "Labor cost note is optional; whitespace is permitted.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string LaborCostNoteTooLong = "CareTask.LaborCostNote.TooLong";

    [ValidationCodeMetadata(
        Description = "Correction reason exceeds maximum length.",
        Conditions = "correctionReason exceeds 500 characters after trimming.",
        Distinctions = "A missing reason on a correction is the business error CareTask.LaborCostCorrectionReasonRequired, not this code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionReasonTooLong = "CareTask.CorrectionReason.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid format.",
        Conditions = "rowVersion is not exactly eight bytes.",
        Distinctions = "The row version must contain exactly eight bytes.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "CareTask.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Execution period start date is outside the supported range.",
        Conditions = "fromDate is earlier than 2000-01-01 or later than 2100-12-31 on the executed care task list.",
        Distinctions = "The date is a Vietnam calendar day compared with executionDate; a malformed date is reported as Common.InvalidInputType instead.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateOutOfRange = "CareTask.FromDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Execution period end date is outside the supported range.",
        Conditions = "toDate is earlier than 2000-01-01 or later than 2100-12-31 on the executed care task list.",
        Distinctions = "The date is a Vietnam calendar day compared with executionDate; a malformed date is reported as Common.InvalidInputType instead.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateOutOfRange = "CareTask.ToDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Rework reason is required.",
        Conditions = "Rework reason is missing, null, empty, or whitespace when requesting rework on a care task.",
        Distinctions = "Field-level validation error for mandatory rework reason per SPEC §3.1 ACT-03.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReworkReasonRequired = "CareTask.ReworkReason.Required";

    [ValidationCodeMetadata(
        Description = "Rework reason cannot exceed 500 characters.",
        Conditions = "Rework reason string length exceeds maximum limit of 500 characters.",
        Distinctions = "Field-level validation error for rework reason length per SPEC §3.1 ACT-03, ERR-06.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReworkReasonMaxLength = "CareTask.ReworkReason.MaxLength";

    [ValidationCodeMetadata(
        Description = "Resource verification item has invalid quantities or scale.",
        Conditions = "Material quantity is negative or exceeds 4 decimal places, or tool quantities are negative or not whole numbers.",
        Distinctions = "Field-level validation error for resource verification items per SPEC §3.1 ACT-05, ERR-07.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResourceVerificationsItemInvalid = "CareTask.ResourceVerifications.ItemInvalid";

    [ValidationCodeMetadata(
        Description = "Actual verified date cannot be in the future.",
        Conditions = "Actual verified date is later than today according to Vietnam time zone (UTC+7).",
        Distinctions = "Field-level validation error for actual verified date per SPEC §3.1 ACT-05, ERR-09.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ActualVerifiedDateFutureDate = "CareTask.ActualVerifiedDate.FutureDate";

    [ValidationCodeMetadata(
        Description = "Total labor cost is invalid.",
        Conditions = "Total labor cost is negative, exceeds maximum allowed limit, or has more than two decimal places.",
        Distinctions = "Field-level validation error for total labor cost per SPEC §3.1 ACT-05, ERR-09.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TotalLaborCostInvalid = "CareTask.TotalLaborCost.Invalid";

    [ValidationCodeMetadata(
        Description = "Photo attachment IDs are required.",
        Conditions = "Photo attachment IDs list is null, empty, or contains an empty GUID when reporting care task completion.",
        Distinctions = "Field-level validation error for mandatory photo attachments per SPEC §3.1 ACT-02, ERR-04.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoAttachmentIdsRequired = "CareTask.PhotoAttachmentIds.Required";

    [ValidationCodeMetadata(
        Description = "Photo attachment IDs exceed maximum limit.",
        Conditions = "Photo attachment IDs list contains more than 10 photo GUIDs when reporting care task completion.",
        Distinctions = "Field-level validation error for photo attachment count limit per SPEC §3.1 ACT-02, ERR-04.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoAttachmentIdsExceedsLimit = "CareTask.PhotoAttachmentIds.ExceedsLimit";

    [ValidationCodeMetadata(
        Description = "Completion notes exceed maximum length.",
        Conditions = "Completion notes string length exceeds maximum limit of 500 characters when reporting care task completion.",
        Distinctions = "Field-level validation error for completion notes length per SPEC §3.1 ACT-02, ERR-05.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CompletionNotesMaxLength = "CareTask.CompletionNotes.MaxLength";

    [ValidationCodeMetadata(
        Description = "Care task identifier is required.",
        Conditions = "Care task identifier is missing, null, or empty GUID in task photo queries.",
        Distinctions = "Field-level validation error for care task identifier in photo streaming query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TaskIdRequired = "CareTask.TaskId.Required";

    [ValidationCodeMetadata(
        Description = "Photo identifier is required.",
        Conditions = "Photo identifier is missing, null, or empty GUID in task photo queries.",
        Distinctions = "Field-level validation error for photo identifier in photo streaming query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoIdRequired = "CareTask.PhotoId.Required";

    [ValidationCodeMetadata(
        Description = "Photo file source is required.",
        Conditions = "UploadCareTaskPhotoCommand FileSource is null.",
        Distinctions = "Field-level validation error for mandatory multipart photo stream source.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FileSourceRequired = "CareTask.FileSource.Required";

    [ValidationCodeMetadata(
        Description = "Execution date cannot be in the past.",
        Conditions = "executionDate is earlier than today's business date in Vietnam timezone.",
        Distinctions = "Field-level date bound guard for corrective care task creation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExecutionDatePastDateNotAllowed = "CareTask.ExecutionDate.PastDateNotAllowed";

    [ValidationCodeMetadata(
        Description = "Chosen treatment is required.",
        Conditions = "chosenTreatment is null, empty, or consists only of whitespace.",
        Distinctions = "Field-level requirement guard for corrective care task treatment.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TreatmentRequired = "CareTask.Treatment.Required";

    [ValidationCodeMetadata(
        Description = "Chosen treatment cannot exceed 500 characters.",
        Conditions = "chosenTreatment exceeds 500 characters after trimming.",
        Distinctions = "Field-level maximum length guard for corrective care task treatment.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TreatmentTooLong = "CareTask.Treatment.TooLong";

    [ValidationCodeMetadata(
        Description = "Finding row version concurrency token is required.",
        Conditions = "findingRowVersion is missing, null, empty, or whitespace.",
        Distinctions = "Field-level presence guard for parent finding concurrency token on corrective care task creation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FindingRowVersionRequired = "CareTask.FindingRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Finding row version concurrency token has an invalid format.",
        Conditions = "findingRowVersion is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level format guard for parent finding concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FindingRowVersionInvalidFormat = "CareTask.FindingRowVersion.InvalidFormat";
}
