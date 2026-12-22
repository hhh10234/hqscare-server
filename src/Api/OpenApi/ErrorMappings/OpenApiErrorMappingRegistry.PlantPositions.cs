using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterPlantPositions()
    {
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.DeletePositionAsync),
            expectedOperationId: "PlantPositions_DeletePosition",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.PositionIdRequired,
                    PlantPositionValidationCodes.RowVersionRequired,
                    PlantPositionValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotDeleteWithActivePlant.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a plant position that currently has an active plant.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position has been modified by another operation.");
            });

        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.ClearRowPositionsAsync),
            expectedOperationId: "PlantPositions_ClearRowPositions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.RowVersionRequired,
                    PlantPositionValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotClearRowWithActivePlants.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot clear plant positions from a row that has active plants.");
            });

        // 27. PlantPositions_PreviewPositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.PreviewPositionsAsync),
            expectedOperationId: "PlantPositions_PreviewPositions",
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
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.ModeInvalid,
                    PlantPositionValidationCodes.CountPositiveRequired,
                    PlantPositionValidationCodes.CountOutOfRange,
                    PlantPositionValidationCodes.PositionCodeOverflow,
                    PlantPositionValidationCodes.AppendRequiresExistingPositions);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotRegenerateWithPlants.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot regenerate positions for a planting row that already has plants.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.RowLengthExhausted.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row length is exhausted and cannot accommodate additional positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ReductionNotSupported.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reducing the number of plant positions on a row is not supported.");
            });

        // 28. PlantPositions_ConfigurePositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.ConfigurePositionsAsync),
            expectedOperationId: "PlantPositions_ConfigurePositions",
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
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.ModeInvalid,
                    PlantPositionValidationCodes.CountPositiveRequired,
                    PlantPositionValidationCodes.CountOutOfRange,
                    PlantPositionValidationCodes.PositionCodeOverflow,
                    PlantPositionValidationCodes.LayoutSnapshotTokenRequired,
                    PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat,
                    PlantPositionValidationCodes.AppendRequiresExistingPositions);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.AppendRequiresExistingPositions.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Append mode requires existing positions on the planting row.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotRegenerateWithPlants.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot regenerate positions for a planting row that already has plants.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.LayoutStale.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The layout snapshot is stale due to concurrent modifications.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.RowLengthExhausted.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row length is exhausted and cannot accommodate additional positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ReductionNotSupported.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reducing the number of plant positions on a row is not supported.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 29. PlantPositions_CorrectPositionCoordinates
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.CorrectPositionCoordinatesAsync),
            expectedOperationId: "PlantPositions_CorrectPositionCoordinates",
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
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.PositionIdRequired,
                    PlantPositionValidationCodes.CoordinatesRequired,
                    PlantPositionValidationCodes.CoordinatesInvalidFormat,
                    PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange,
                    PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange,
                    PlantPositionValidationCodes.RowVersionRequired,
                    PlantPositionValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position has been modified by another operation.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 30. PlantPositions_GetPositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.GetPositionsAsync),
            expectedOperationId: "PlantPositions_GetPositions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
            });
    }
}
