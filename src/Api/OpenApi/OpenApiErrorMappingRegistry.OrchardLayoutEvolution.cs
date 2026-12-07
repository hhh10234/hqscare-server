using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOrchardLayoutEvolution()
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

        ForAction<OrchardsController>(
            nameof(OrchardsController.RelocateOrchardAsync),
            expectedOperationId: "Orchards_RelocateOrchard",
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
                    OrchardValidationCodes.OrchardIdRequired,
                    OrchardValidationCodes.TargetCenterRequired,
                    OrchardValidationCodes.TargetCenterInvalidFormat,
                    OrchardValidationCodes.TargetCenterLongitudeOutOfRange,
                    OrchardValidationCodes.TargetCenterLatitudeOutOfRange,
                    OrchardValidationCodes.BoundaryRowVersionRequired,
                    OrchardValidationCodes.BoundaryRowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.InvalidBoundaryGeometry.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The relocated orchard boundary geometry falls outside valid spatial coordinate bounds.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.BoundaryRequiredForRelocation.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard must have a configured boundary before it can be relocated.");
            });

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

        ForAction<OrchardsController>(
            nameof(OrchardsController.CreateLayoutVersionAsync),
            expectedOperationId: "Orchards_CreateLayoutVersion",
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
                    OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionNameRequired,
                    OrchardLayoutVersionValidationCodes.VersionNameTooLong,
                    OrchardLayoutVersionValidationCodes.VersionNameInvalidUnicode,
                    OrchardLayoutVersionValidationCodes.NotesTooLong,
                    OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The specified crop season was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    OrchardLayoutVersionErrors.MaxManualVersionsExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard has reached the maximum allowed number of manual layout versions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.MapReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Capturing the orchard layout snapshot exceeds the maximum supported spatial complexity budget.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.GetLayoutVersionsAsync),
            expectedOperationId: "Orchards_GetLayoutVersions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue,
                    OrchardLayoutVersionValidationCodes.SourceTypeInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.GetLayoutVersionByIdAsync),
            expectedOperationId: "Orchards_GetLayoutVersionById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    OrchardLayoutVersionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard layout version was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.MapReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The layout version detail dataset exceeds the maximum limit allowed for a complete map read.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.UpdateLayoutVersionAsync),
            expectedOperationId: "Orchards_UpdateLayoutVersion",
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
                    OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionNameRequired,
                    OrchardLayoutVersionValidationCodes.VersionNameTooLong,
                    OrchardLayoutVersionValidationCodes.VersionNameInvalidUnicode,
                    OrchardLayoutVersionValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    OrchardLayoutVersionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard layout version was not found or does not belong to the orchard.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.DeleteLayoutVersionAsync),
            expectedOperationId: "Orchards_DeleteLayoutVersion",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                    OrchardLayoutVersionValidationCodes.VersionIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    OrchardLayoutVersionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard layout version was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    OrchardLayoutVersionErrors.CannotDeleteSystemVersion.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "System-captured orchard layout versions cannot be deleted.");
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
    }
}
