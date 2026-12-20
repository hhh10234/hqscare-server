using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterPlants()
    {
        // 19. Plants_ChangeStatus (UC-039)
        ForAction<PlantsController>(
            nameof(PlantsController.ChangeStatusAsync),
            expectedOperationId: "Plants_ChangeStatus",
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
                    PlantValidationCodes.IdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.NewStatusRequired,
                    PlantValidationCodes.NewStatusInvalidValue,
                    PlantValidationCodes.EffectiveDateRequired,
                    PlantValidationCodes.ReasonRequired,
                    PlantValidationCodes.ReasonTooLong,
                    PlantValidationCodes.ConfirmedOpenTasksVersionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is earlier than the plant's planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or belongs to another owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CannotChangeTerminalPlant.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant has already ended (Dead, Removed or Ended).");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.OpenTasksNotConfirmedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Open care or corrective tasks target the plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the plant is inactive.");
            });

        // 20. Plants_Replace (UC-040)
        ForAction<PlantsController>(
            nameof(PlantsController.ReplaceAsync),
            expectedOperationId: "Plants_Replace",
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
                    PlantValidationCodes.PlantPositionIdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.RowVersionNotAllowed,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    PlantValidationCodes.ReasonTooLong,
                    PlantValidationCodes.ConfirmedOpenTasksVersionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.PlantingDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusReasonRequired.Code,
                    ErrorPayloadLocation.Both,
                    "The position still has an active plant and no reason was given for ending it.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the active old plant's planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the date the already-ended old plant ended.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position does not exist or belongs to another owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.NoPlantToReplace.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The position has never had a plant; register a plant instead.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CurrentPlantChanged.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "currentPlantId does not match the position's active plant (or the position has none); reload the position and confirm again.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety is retired.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.OpenTasksNotConfirmedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Open care or corrective tasks target the active old plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the position is inactive.");
            });

        // 20b. Plants_UpdateInformation (UC-038)
        ForAction<PlantsController>(
            nameof(PlantsController.UpdateInformationAsync),
            expectedOperationId: "Plants_UpdateInformation",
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
                    PlantValidationCodes.IdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    RegisterPlantsValidationCodes.PlantingDateInFuture,
                    RegisterPlantsValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.PlantingDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The planting date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is earlier than the planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the date the predecessor plant ended.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The specified variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CannotChangeTerminalPlant.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Terminal plant information cannot be updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The specified variety is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the plant is inactive.");
            });

        // 32. Plants_GetById (UC-043)
        ForAction<PlantsController>(
            nameof(PlantsController.GetByIdAsync),
            expectedOperationId: "Plants_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantValidationCodes.IdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Plant ID route parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or does not belong to the authenticated owner's orchard.");
            });

        // 33. Plants_GetPositionHistory (UC-043)
        ForAction<PlantsController>(
            nameof(PlantsController.GetPositionHistoryAsync),
            expectedOperationId: "Plants_GetPositionHistory",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantValidationCodes.PlantPositionIdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Plant position ID route parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position does not exist or does not belong to the authenticated owner's orchard.");
            });

        // Plants_RegisterPlants (UC-037)
        ForAction<PlantsController>(
            nameof(PlantsController.RegisterPlantsAsync),
            expectedOperationId: "Plants_RegisterPlants",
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
                    RegisterPlantsValidationCodes.OrchardIdRequired,
                    RegisterPlantsValidationCodes.ModeRequired,
                    RegisterPlantsValidationCodes.PositionIdsRequired,
                    RegisterPlantsValidationCodes.PositionIdsEmpty,
                    RegisterPlantsValidationCodes.PositionIdsOutOfRange,
                    RegisterPlantsValidationCodes.PositionIdsDuplicate,
                    RegisterPlantsValidationCodes.PositionIdsInvalidElement,
                    RegisterPlantsValidationCodes.PositionIdsNotAllowed,
                    RegisterPlantsValidationCodes.ZoneIdRequired,
                    RegisterPlantsValidationCodes.ZoneIdNotAllowed,
                    RegisterPlantsValidationCodes.RowIdRequired,
                    RegisterPlantsValidationCodes.RowIdNotAllowed,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    RegisterPlantsValidationCodes.PlantingDateInFuture,
                    RegisterPlantsValidationCodes.InitialStatusInvalidValue,
                    RegisterPlantsValidationCodes.StatusEffectiveDateRequired,
                    RegisterPlantsValidationCodes.StatusEffectiveDateMismatchWithPlantingDate,
                    RegisterPlantsValidationCodes.StatusEffectiveDateBeforePlantingDate,
                    RegisterPlantsValidationCodes.StatusEffectiveDateInFuture,
                    RegisterPlantsValidationCodes.StatusReasonRequired,
                    RegisterPlantsValidationCodes.StatusReasonNotAllowed,
                    PlantValidationCodes.ReasonTooLong,
                    RegisterPlantsValidationCodes.NotesTooLong,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed,
                    RegisterPlantsValidationCodes.ConfirmationNotAllowedForEmptyMode);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    PlantErrors.BatchSizeExceededCode,
                    PlantErrors.RowHasNoPositionsCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantPositionErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyErrors.Inactive.Code,
                    PlantErrors.PositionRequiresReplacementCode,
                    PlantErrors.AllPositionsOccupiedCode,
                    PlantErrors.OccupiedPositionsConfirmationRequiredCode,
                    PlantErrors.StaleConfirmationSnapshotCode,
                    PlantErrors.ActivePlantAlreadyExistsAtPositionCode);
            });
    }
}
