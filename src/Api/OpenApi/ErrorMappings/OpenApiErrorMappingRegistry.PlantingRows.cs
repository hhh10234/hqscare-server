using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterPlantingRows()
    {
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.PreviewAutoGenerateLayoutAsync),
            expectedOperationId: "PlantingRows_PreviewAutoGenerateLayout",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.DirectionModeRequired,
                    PlantingRowValidationCodes.DirectionModeInvalidValue,
                    PlantingRowValidationCodes.ReferenceEdgeIndexRequired,
                    PlantingRowValidationCodes.ReferenceEdgeIndexOutOfRange,
                    PlantingRowValidationCodes.BearingDegreesRequired,
                    PlantingRowValidationCodes.BearingDegreesOutOfRange,
                    PlantingRowValidationCodes.RowSizingModeRequired,
                    PlantingRowValidationCodes.RowSizingModeInvalidValue,
                    PlantingRowValidationCodes.RowCountRequired,
                    PlantingRowValidationCodes.RowCountOutOfRange,
                    PlantingRowValidationCodes.RowSpacingMetersRequired,
                    PlantingRowValidationCodes.RowSpacingMetersOutOfRange,
                    PlantingRowValidationCodes.PositionSizingModeRequired,
                    PlantingRowValidationCodes.PositionSizingModeInvalidValue,
                    PlantingRowValidationCodes.PositionsPerRowRequired,
                    PlantingRowValidationCodes.PositionsPerRowOutOfRange,
                    PlantingRowValidationCodes.PlantSpacingMetersRequired,
                    PlantingRowValidationCodes.PlantSpacingMetersOutOfRange,
                    PlantingRowValidationCodes.BoundaryMarginMetersOutOfRange,
                    PlantingRowValidationCodes.RowNamePrefixTooLong,
                    PlantingRowValidationCodes.RowNamePrefixInvalidUnicode,
                    PlantingRowValidationCodes.ZoneRowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.InsufficientAreaForAutoLayout.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon area is insufficient for the requested auto-layout parameters.");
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
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.AlreadyHasPlantingRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot generate planting rows into a zone that already has planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested auto-layout exceeds the configured resource budget limit.");
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.AutoGenerateLayoutAsync),
            expectedOperationId: "PlantingRows_AutoGenerateLayout",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.DirectionModeRequired,
                    PlantingRowValidationCodes.DirectionModeInvalidValue,
                    PlantingRowValidationCodes.ReferenceEdgeIndexRequired,
                    PlantingRowValidationCodes.ReferenceEdgeIndexOutOfRange,
                    PlantingRowValidationCodes.BearingDegreesRequired,
                    PlantingRowValidationCodes.BearingDegreesOutOfRange,
                    PlantingRowValidationCodes.RowSizingModeRequired,
                    PlantingRowValidationCodes.RowSizingModeInvalidValue,
                    PlantingRowValidationCodes.RowCountRequired,
                    PlantingRowValidationCodes.RowCountOutOfRange,
                    PlantingRowValidationCodes.RowSpacingMetersRequired,
                    PlantingRowValidationCodes.RowSpacingMetersOutOfRange,
                    PlantingRowValidationCodes.PositionSizingModeRequired,
                    PlantingRowValidationCodes.PositionSizingModeInvalidValue,
                    PlantingRowValidationCodes.PositionsPerRowRequired,
                    PlantingRowValidationCodes.PositionsPerRowOutOfRange,
                    PlantingRowValidationCodes.PlantSpacingMetersRequired,
                    PlantingRowValidationCodes.PlantSpacingMetersOutOfRange,
                    PlantingRowValidationCodes.BoundaryMarginMetersOutOfRange,
                    PlantingRowValidationCodes.RowNamePrefixTooLong,
                    PlantingRowValidationCodes.RowNamePrefixInvalidUnicode,
                    PlantingRowValidationCodes.ZoneRowVersionRequired,
                    PlantingRowValidationCodes.ZoneRowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.InsufficientAreaForAutoLayout.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon area is insufficient for the requested auto-layout parameters.");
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
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.AlreadyHasPlantingRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot generate planting rows into a zone that already has planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Generated planting row name conflicts with an existing planting row in the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested auto-layout exceeds the configured resource budget limit.");
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.CopyLayoutFromVersionAsync),
            expectedOperationId: "PlantingRows_CopyLayoutFromVersion",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionIdRequired,
                    OrchardLayoutVersionValidationCodes.SourceZoneIdRequired,
                    PlantingRowValidationCodes.ZoneRowVersionRequired,
                    PlantingRowValidationCodes.ZoneRowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    OrchardLayoutVersionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard layout version was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    OrchardLayoutVersionErrors.SourceZoneNotFoundInVersionCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The source zone was not found in the selected orchard layout version.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.AlreadyHasPlantingRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot copy planting rows into a zone that already has planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The layout from the selected version is incompatible with the current zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Copied planting row name conflicts with an existing planting row in the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The copied layout exceeds the configured resource budget limit.");
            });

        // 22. PlantingRows_GetRows
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetRowsAsync),
            expectedOperationId: "PlantingRows_GetRows",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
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
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetNameOptionsAsync),
            expectedOperationId: "PlantingRows_GetNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired, PlantingRowValidationCodes.ZoneIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong);
                mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The zone was not found or does not belong to the orchard.");
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.CreateByNameAsync),
            expectedOperationId: "PlantingRows_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired, PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowNameRequired, PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired, PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode, "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(StatusCodes.Status400BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode, "The planting row is not within the zone polygon.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The zone was not found or does not belong to the orchard.");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode, "A concurrency conflict occurred.");
            });

        // 23. PlantingRows_GetRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetRowAsync),
            expectedOperationId: "PlantingRows_GetRow",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired);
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
            });

        // 24. PlantingRows_CreateRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.CreateRowAsync),
            expectedOperationId: "PlantingRows_CreateRow",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowNameRequired,
                    PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired,
                    PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row is not within the zone polygon.");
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
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 25. PlantingRows_UpdateRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.UpdateRowAsync),
            expectedOperationId: "PlantingRows_UpdateRow",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired,
                    PlantingRowValidationCodes.RowNameRequired,
                    PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired,
                    PlantingRowValidationCodes.RowLineGeometryInvalidFormat,
                    PlantingRowValidationCodes.RowVersionRequired,
                    PlantingRowValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row is not within the zone polygon.");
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
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    PlantingRowErrors.DistanceCalculationFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Geodetic distance calculation failed due to resource or time limit exhaustion.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
            });

        // 26. PlantingRows_DeleteRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.DeleteRowAsync),
            expectedOperationId: "PlantingRows_DeleteRow",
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
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired,
                    PlantingRowValidationCodes.RowVersionRequired,
                    PlantingRowValidationCodes.RowVersionInvalidFormat);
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
                    PlantingRowErrors.CannotDeleteWithPositions.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a planting row that contains plant positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantingRowErrors.CannotDeleteWithHistory.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a planting row that has associated historical records.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });
    }
}
