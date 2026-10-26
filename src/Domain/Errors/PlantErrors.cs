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
        Description = "Status effective date is earlier than the planting date of the plant.",
        Conditions = "Changing the status of an active plant with an effective date before its stored planting date.",
        Distinctions = "Conflict with stored plant data per UC-039 alt flow 4.2; distinct from Plant.StatusEffectiveDateBeforePlantingDate used when creating plants.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StatusDateBeforePlanting =
        Error.Conflict("Plant.StatusDateBeforePlanting", "Status effective date cannot be earlier than the planting date of the plant.");

    [ErrorMetadata(
        Description = "Open care or corrective tasks target the plant and were not confirmed.",
        Conditions = "Changing the status of a plant that still has open plant-level tasks without confirmOpenTasks = true.",
        Distinctions = "Response also carries openTasks; resend with confirmOpenTasks = true to proceed (UC-039 alt flow 4.1).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OpenTasksNotConfirmed =
        Error.Conflict("Plant.OpenTasksNotConfirmed", "Open tasks target this plant; confirm them before changing its status.");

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

    [ErrorMetadata(
        Description = "An active plant already exists at this plant position.",
        Conditions = "Attempting to create an active plant at a position where an active plant is already present.",
        Distinctions = "Enforces unique active plant per position rule per GBR-37.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActivePlantAlreadyExistsAtPosition =
        Error.Conflict("Plant.ActivePlantAlreadyExistsAtPosition", "An active plant already exists at this plant position.");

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
}
