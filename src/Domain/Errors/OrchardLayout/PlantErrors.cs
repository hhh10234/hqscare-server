using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class PlantErrors
{
    public const string NotFoundCode = "Plant.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The plant was not found.",
        Conditions = "The requested plant ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Plant with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Planting date cannot be in the future.",
        Conditions = "The supplied planting date is after today.",
        Distinctions = "Enforces date validity per UC-037 alt flow 4.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PlantingDateInFuture =
        Error.Validation("Plant.PlantingDateInFuture", "Planting date cannot be in the future.");

    [ErrorMetadata(
        Description = "Status effective date cannot be earlier than planting date.",
        Conditions = "The supplied status effective date precedes the planting date.",
        Distinctions = "Enforces biological timeline constraint per UC-039 alt flow 4.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusEffectiveDateBeforePlantingDate =
        Error.Validation("Plant.StatusEffectiveDateBeforePlantingDate", "Status effective date cannot be earlier than planting date.");

    [ErrorMetadata(
        Description = "Status effective date cannot be in the future.",
        Conditions = "The supplied status effective date is after today.",
        Distinctions = "Enforces audit and status timeline constraint per UC-039 alt flow 4.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusEffectiveDateInFuture =
        Error.Validation("Plant.StatusEffectiveDateInFuture", "Status effective date cannot be in the future.");

    [ErrorMetadata(
        Description = "Status reason is required for terminal or non-active status.",
        Conditions = "Ending a plant or registering a historical plant with non-active status requires a reason.",
        Distinctions = "Enforces reason requirement per UC-039 and GBR-13.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusReasonRequired =
        Error.Validation("Plant.StatusReasonRequired", "Status reason is required when setting terminal or non-active status.");

    [ErrorMetadata(
        Description = "Cannot change status of a plant in terminal status.",
        Conditions = "Attempting to change status or effective date of a plant that is already Dead, Removed, or Ended.",
        Distinctions = "Enforces immutable terminal state machine per GBR-13, GBR-38, and conceptual:350.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotChangeTerminalPlant =
        Error.Conflict("Plant.CannotChangeTerminalPlant", "Cannot change status or details of a plant in terminal status.");

    [ErrorMetadata(
        Description = "Only active plants can be ended.",
        Conditions = "Attempting to end a plant that is not in Active status.",
        Distinctions = "Enforces lifecycle transition rule per UC-039.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotEndNonActivePlant =
        Error.Conflict("Plant.CannotEndNonActivePlant", "Only active plants can be ended.");

    [ErrorMetadata(
        Description = "Target plant is already active.",
        Conditions = "Attempting to activate an already active plant.",
        Distinctions = "State transition conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("Plant.AlreadyActive", "The plant is already active.");

    public const string ActivePlantAlreadyExistsAtPositionCode = "Plant.ActivePlantAlreadyExistsAtPosition";

    [ErrorMetadata(ActivePlantAlreadyExistsAtPositionCode,
        Description = "An active plant already exists at this plant position.",
        Conditions = "Attempting to create an active plant at a position where an active plant is already present.",
        Distinctions = "Enforces unique active plant per position rule per GBR-37.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActivePlantAlreadyExistsAtPosition =
        Error.Conflict(ActivePlantAlreadyExistsAtPositionCode, "An active plant already exists at this plant position.");

    [ErrorMetadata(
        Description = "Replacement planting date cannot be earlier than old plant status effective date.",
        Conditions = "The new plant's planting date precedes the old plant's status effective date.",
        Distinctions = "Enforces chronological succession timeline per UC-040.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReplacementPlantingDateBeforeOldPlantEffectiveDate =
        Error.Validation("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "Replacement planting date cannot be earlier than the old plant status effective date.");

    [ErrorMetadata(
        Description = "Lifecycle status is invalid or undefined.",
        Conditions = "The supplied lifecycle status is not defined in the plant lifecycle state machine.",
        Distinctions = "Enforces enum value validity per schema 4.5.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidLifecycleStatus =
        Error.Validation("Plant.InvalidLifecycleStatus", "Lifecycle status is invalid or undefined.");

    [ErrorMetadata(
        Description = "Target status is not a valid terminal status.",
        Conditions = "Ending a plant requires a terminal status: Dead, Removed, or Ended.",
        Distinctions = "Enforces terminal transition rules per GBR-13 and UC-039.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidTerminalStatus =
        Error.Validation("Plant.InvalidTerminalStatus", "Target status is not a valid terminal status (must be Dead, Removed, or Ended).");

    [ErrorMetadata(
        Description = "Old plant terminal status on replacement must be Removed or Ended.",
        Conditions = "Replacing an active plant requires old plant terminal status to be Removed or Ended, not Dead.",
        Distinctions = "Enforces replacement state transition per TC-08 and UC-040.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidReplacementTerminalStatus =
        Error.Validation("Plant.InvalidReplacementTerminalStatus", "Old plant terminal status on replacement must be Removed or Ended.");

    public const string OpenTasksNotConfirmedCode = "Plant.OpenTasksNotConfirmed";

    [ErrorMetadata(
        Description = "The plant has open tasks that must be confirmed before its status changes.",
        Conditions = "The plant is targeted by Scheduled, InProgress or Completed (not Verified) care or corrective tasks and the request's confirmedOpenTasksVersion does not match the current set of open tasks.",
        Distinctions = "UC-039 alt flow 4.1; the response carries the openTasks, openTaskCount and openTasksVersion extensions.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OpenTasksNotConfirmed =
        Error.Conflict(OpenTasksNotConfirmedCode, "The plant has open care or corrective tasks; confirm to change its status.");

    [ErrorMetadata(
        Description = "The plant position has no plant to replace.",
        Conditions = "The plant position has never had a plant; a first plant is registered through UC-037 instead.",
        Distinctions = "UC-040 precondition; distinct from PlantPosition.NotFound (position missing or owned by another owner).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoPlantToReplace =
        Error.Conflict("Plant.NoPlantToReplace", "The plant position has no current or ended plant to replace.");

    [ErrorMetadata(
        Description = "The plant at the position is not the one the request was based on.",
        Conditions = "currentPlantId differs from the position's active plant, is set while the position has no active plant, or is null while it has one.",
        Distinctions = "UC-040 stale-request guard: the client reloads the position and asks the user again. Distinct from Common.ConcurrencyConflict (two saves racing).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CurrentPlantChanged =
        Error.Conflict("Plant.CurrentPlantChanged", "The plant at the position has changed since the request was prepared; reload and try again.");

    public const string PositionRequiresReplacementCode = "Plant.PositionRequiresReplacement";

    [ErrorMetadata(PositionRequiresReplacementCode,
        Description = "One or more plant positions previously had plants and require replacement.",
        Conditions = "Registering plants on a position that has historical plant records; UC-040 replacement workflow must be used instead.",
        Distinctions = "Protects chronological succession and lifecycle history per GBR-38 and UC-037 Policy 2A.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PositionRequiresReplacement =
        Error.Conflict(PositionRequiresReplacementCode, "One or more plant positions previously had plants and require replacement through the replacement workflow.");

    public const string AllPositionsOccupiedCode = "Plant.AllPositionsOccupied";

    [ErrorMetadata(AllPositionsOccupiedCode,
        Description = "All requested plant positions are already occupied by active plants.",
        Conditions = "Every position targeted by the registration request already has an active plant.",
        Distinctions = "Enforces unique active plant per position rule per GBR-37 and UC-037.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AllPositionsOccupied =
        Error.Conflict(AllPositionsOccupiedCode, "All requested plant positions are already occupied by active plants.");

    public const string OccupiedPositionsConfirmationRequiredCode = "Plant.OccupiedPositionsConfirmationRequired";

    [ErrorMetadata(OccupiedPositionsConfirmationRequiredCode,
        Description = "Some plant positions are already occupied; confirmation is required.",
        Conditions = "A subset of the selected positions has active plants and confirmation token was not provided.",
        Distinctions = "Requires explicit user confirmation with snapshot token before registering remaining positions (UC-037).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OccupiedPositionsConfirmationRequired =
        Error.Conflict(OccupiedPositionsConfirmationRequiredCode, "Some plant positions are already occupied; confirmation is required to register the remaining positions.");

    public const string StaleConfirmationSnapshotCode = "Plant.StaleConfirmationSnapshot";

    [ErrorMetadata(StaleConfirmationSnapshotCode,
        Description = "Confirmation snapshot is stale or does not match live state.",
        Conditions = "The supplied confirmationSnapshotToken does not match the canonical SHA-256 digest of live position states.",
        Distinctions = "Guards against race conditions and stale writes during registration confirmation (UC-037).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StaleConfirmationSnapshot =
        Error.Conflict(StaleConfirmationSnapshotCode, "The plant positions state has changed since the confirmation snapshot was taken; reload and confirm again.");

    public const string BatchSizeExceededCode = "Plant.BatchSizeExceeded";

    [ErrorMetadata(BatchSizeExceededCode,
        Description = "Registration batch size exceeds the maximum limit.",
        Conditions = "The number of positions targeted by the registration exceeds 500.",
        Distinctions = "Enforces defensive resource cap of 500 positions per request (UC-037 §14.4).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BatchSizeExceeded =
        Error.Validation(BatchSizeExceededCode, "The number of positions in a single registration batch cannot exceed 500.");

    public const string RowHasNoPositionsCode = "Plant.RowHasNoPositions";

    [ErrorMetadata(RowHasNoPositionsCode,
        Description = "The planting row has no physical plant positions.",
        Conditions = "AllEmptyInRow mode was requested on a planting row with zero total plant positions.",
        Distinctions = "Differentiates empty physical rows from rows where all positions are occupied (UC-037 §14.4).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RowHasNoPositions =
        Error.Validation(RowHasNoPositionsCode, "The planting row has no physical plant positions.");

    public const string StatusEffectiveDateMismatchWithPlantingDateCode = "Plant.StatusEffectiveDateMismatchWithPlantingDate";

    [ErrorMetadata(StatusEffectiveDateMismatchWithPlantingDateCode,
        Description = "Status effective date must match planting date for active plants.",
        Conditions = "When registering an active plant, statusEffectiveDate was provided and does not equal plantingDate.",
        Distinctions = "Enforces date consistency for active plants per GBR-40 and UC-037.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusEffectiveDateMismatchWithPlantingDate =
        Error.Validation(StatusEffectiveDateMismatchWithPlantingDateCode, "For active plants, status effective date must either be omitted, null, or match the planting date.");

    public const string StatusReasonNotAllowedForActiveStatusCode = "Plant.StatusReasonNotAllowedForActiveStatus";

    [ErrorMetadata(StatusReasonNotAllowedForActiveStatusCode,
        Description = "Status reason is not permitted when registering an active plant.",
        Conditions = "A non-blank statusReason was supplied for a plant whose initial status is Active.",
        Distinctions = "Enforces reason restriction per GBR-41 and UC-037.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusReasonNotAllowedForActiveStatus =
        Error.Validation(StatusReasonNotAllowedForActiveStatusCode, "Status reason is not permitted when registering a plant with Active status.");
}
