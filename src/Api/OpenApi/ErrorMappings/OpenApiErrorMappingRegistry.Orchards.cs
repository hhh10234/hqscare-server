using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.CareSchedule.Validation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOrchards()
    {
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
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.BoundaryOverlapsAnotherOrchard.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The relocated boundary shares interior area with another orchard; touching is allowed.");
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

        // 12. Orchards_GetBoundary
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetBoundaryAsync),
            expectedOperationId: "Orchards_GetBoundary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // 13. Orchards_ConfigureBoundary
        ForAction<OrchardsController>(
            nameof(OrchardsController.ConfigureBoundaryAsync),
            expectedOperationId: "Orchards_ConfigureBoundary",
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
                    MemberOrchardValidationCodes.BoundaryRequired,
                    MemberOrchardValidationCodes.BoundaryInvalidFormat,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The corrected orchard boundary must cover all existing zones.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Orchard must be active to configure boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.BoundaryOverlapsAnotherOrchard.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The boundary shares interior area with another orchard; touching is allowed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 14. Orchards_GetZones
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZonesAsync),
            expectedOperationId: "Orchards_GetZones",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZoneNameOptionsAsync),
            expectedOperationId: "Orchards_GetZoneNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // 14b. Orchards_GetAllZones
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetAllZonesAsync),
            expectedOperationId: "Orchards_GetAllZones",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.MapReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard zone dataset exceeds the maximum limit allowed for a complete map read.");
            });

        // 14c. Orchards_GetSpatialSummary (UC-044)
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetSpatialSummaryAsync),
            expectedOperationId: "Orchards_GetSpatialSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.FruitTypeUnsupported);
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
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested variety was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested fruit type was not found.");
            });

        // 15. Orchards_GetZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZoneAsync),
            expectedOperationId: "Orchards_GetZone",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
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

        // 16. Orchards_CreateZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.CreateZoneAsync),
            expectedOperationId: "Orchards_CreateZone",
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
                    ZoneValidationCodes.ZoneNameRequired,
                    ZoneValidationCodes.ZoneNameTooLong,
                    ZoneValidationCodes.ZoneNameInvalidUnicode,
                    ZoneValidationCodes.ZonePolygonRequired,
                    ZoneValidationCodes.ZonePolygonInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.NotWithinOrchardBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon is not within the orchard boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OrchardBoundaryRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard must have a configured boundary before zones can be created or updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.ZoneCodeAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A zone with the specified code already exists in this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.ZoneCodeAllocationFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Unable to allocate a unique zone code after the maximum number of attempts.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OverlapsWithExistingZone.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon overlaps with an existing zone in the member orchard.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, ZoneErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized zone name is already in use in the orchard under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 17. Orchards_UpdateZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.UpdateZoneAsync),
            expectedOperationId: "Orchards_UpdateZone",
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
                    ZoneValidationCodes.ZoneNameRequired,
                    ZoneValidationCodes.ZoneNameTooLong,
                    ZoneValidationCodes.ZoneNameInvalidUnicode,
                    ZoneValidationCodes.ZonePolygonRequired,
                    ZoneValidationCodes.ZonePolygonInvalidFormat,
                    ZoneValidationCodes.RowVersionRequired,
                    ZoneValidationCodes.RowVersionInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.NotWithinOrchardBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon is not within the orchard boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.DoesNotContainAllPlantingRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The updated zone polygon must continue to contain all existing planting rows.");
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
                    ZoneErrors.OrchardBoundaryRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard must have a configured boundary before zones can be created or updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OverlapsWithExistingZone.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon overlaps with an existing zone in the member orchard.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, ZoneErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized zone name is already in use in the orchard under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 18. Orchards_DeleteZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.DeleteZoneAsync),
            expectedOperationId: "Orchards_DeleteZone",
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
                    ZoneValidationCodes.RowVersionRequired,
                    ZoneValidationCodes.RowVersionInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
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
                    ZoneErrors.CannotDeleteWithRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a zone that contains planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.CannotDeleteWithHistory.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a zone that has associated historical records.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // Orchards_GetCareSchedule (UC-051)
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetCareScheduleAsync),
            expectedOperationId: "Orchards_GetCareSchedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.CropSeasonIdInvalid,
                    CommonValidationCodes.ZoneIdInvalid,
                    CommonValidationCodes.StageIdInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CareScheduleValidationCodes.DateRangeInvalid,
                    CareScheduleValidationCodes.CareTypeInvalid,
                    CareScheduleValidationCodes.StatusInvalid,
                    CareScheduleValidationCodes.OperationalStateInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    CropSeasonErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    CareScheduleErrors.ConsistentReadUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Consistent read snapshot isolation is unavailable.");
            });
    }
}
