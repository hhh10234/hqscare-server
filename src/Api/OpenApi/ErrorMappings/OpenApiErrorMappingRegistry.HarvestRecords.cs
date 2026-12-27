using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.HarvestRecords.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterHarvestRecords()
    {
        // UC-079 Record Harvest
        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.GetListAsync),
            expectedOperationId: "HarvestRecords_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.GetByIdAsync),
            expectedOperationId: "HarvestRecords_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestRecordErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest record was not found or does not belong to the crop season.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.CreateAsync),
            expectedOperationId: "HarvestRecords_Create",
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
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.HarvestDateRequired,
                    HarvestRecordValidationCodes.HarvestDateInFuture,
                    HarvestRecordValidationCodes.MeasurementUnitIdRequired,
                    HarvestRecordValidationCodes.EnteredQuantityRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesTooMany,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate,
                    HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    HarvestRecordErrors.HarvestDateBeforeSeasonStartCode,
                    HarvestRecordErrors.InvalidMassUnitCode,
                    HarvestRecordErrors.EnteredQuantityMustBePositiveCode,
                    HarvestRecordErrors.EnteredQuantityScaleExceededCode,
                    HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.NormalizedQuantityOverflowCode,
                    HarvestRecordErrors.GradeQuantityMustBePositiveCode,
                    HarvestRecordErrors.GradeQuantityScaleExceededCode,
                    HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode,
                    HarvestRecordErrors.DiscardedQuantityScaleExceededCode,
                    HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.AccumulationOverflowCode,
                    HarvestRecordErrors.ExceedsTotalHarvestedCode,
                    HarvestRecordErrors.GradeVarietyMismatchCode,
                    HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade was not found or does not belong to the orchard of the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.SeasonClosedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season is closed; only corrections of existing harvest records are allowed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.MeasurementUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit is inactive and cannot be selected for new harvest data.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.CorrectAsync),
            expectedOperationId: "HarvestRecords_Correct",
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
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.IdRequired,
                    HarvestRecordValidationCodes.MeasurementUnitIdRequired,
                    HarvestRecordValidationCodes.EnteredQuantityRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesTooMany,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate,
                    HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired,
                    HarvestRecordValidationCodes.CorrectionReasonRequired,
                    HarvestRecordValidationCodes.CorrectionReasonTooLong,
                    HarvestRecordValidationCodes.RowVersionRequired,
                    HarvestRecordValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    HarvestRecordErrors.InvalidMassUnitCode,
                    HarvestRecordErrors.EnteredQuantityMustBePositiveCode,
                    HarvestRecordErrors.EnteredQuantityScaleExceededCode,
                    HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.NormalizedQuantityOverflowCode,
                    HarvestRecordErrors.GradeQuantityMustBePositiveCode,
                    HarvestRecordErrors.GradeQuantityScaleExceededCode,
                    HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode,
                    HarvestRecordErrors.DiscardedQuantityScaleExceededCode,
                    HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.AccumulationOverflowCode,
                    HarvestRecordErrors.ExceedsTotalHarvestedCode,
                    HarvestRecordErrors.GradeVarietyMismatchCode,
                    HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestRecordErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest record was not found or does not belong to the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade was not found or does not belong to the orchard of the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.MeasurementUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit is inactive and cannot replace the unit of the harvest record.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.BelowDeliveredQuantityCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The corrected total in kg is below what the non-cancelled delivery lots of the harvest record already use.");
            });
    }
}
