using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Inspections.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInspections()
    {
        ForAction<InspectionsController>(nameof(InspectionsController.CorrectAsync),
            expectedOperationId: "Inspections_Correct", configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid, CommonValidationCodes.InspectionIdInvalid,
                    InspectionValidationCodes.CorrectionReasonInvalid, InspectionValidationCodes.CorrectionRowVersionInvalid,
                    InspectionValidationCodes.DateRequired, InspectionValidationCodes.ScopeRequired,
                    InspectionValidationCodes.ScopeInvalid, InspectionValidationCodes.ResultRequired,
                    InspectionValidationCodes.ResultInvalid, InspectionValidationCodes.TargetScopeInvalidTarget,
                    InspectionValidationCodes.TargetZoneIdInvalid, InspectionValidationCodes.TargetRowIdInvalid,
                    InspectionValidationCodes.TargetPlantIdInvalid, InspectionValidationCodes.PlannedCareActionIdInvalid,
                    InspectionValidationCodes.NotesTooLong);
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    InspectionResultErrors.FutureDateNotAllowed.Code, InspectionResultErrors.InvalidScope.Code);
                mapping.AddOperationErrors(StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode, InspectionResultErrors.NotFoundCode, ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode, PlantErrors.NotFoundCode, CareActionErrors.NotFoundCode);
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    InspectionResultErrors.LinkedFieldsLocked.Code);
            });

        // Inspections_Create (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.CreateAsync),
            expectedOperationId: "Inspections_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    InspectionValidationCodes.DateRequired,
                    InspectionValidationCodes.ScopeRequired,
                    InspectionValidationCodes.ScopeInvalid,
                    InspectionValidationCodes.ResultRequired,
                    InspectionValidationCodes.ResultInvalid,
                    InspectionValidationCodes.TargetScopeInvalidTarget,
                    InspectionValidationCodes.TargetZoneIdInvalid,
                    InspectionValidationCodes.TargetRowIdInvalid,
                    InspectionValidationCodes.TargetPlantIdInvalid,
                    InspectionValidationCodes.PlannedCareActionIdInvalid,
                    InspectionValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InspectionResultErrors.FutureDateNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Inspection date cannot be in the future relative to the current date in Vietnam timezone.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InspectionResultErrors.InvalidScope.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Inspection scope and target identifier are invalid or inconsistent.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    CareActionErrors.NotFoundCode);
            });

        // Inspections_GetPaged (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.GetPagedAsync),
            expectedOperationId: "Inspections_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    InspectionValidationCodes.ScopeInvalid,
                    InspectionValidationCodes.ResultInvalid,
                    InspectionValidationCodes.DateRangeInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // Inspections_GetById (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.GetByIdAsync),
            expectedOperationId: "Inspections_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.InspectionIdInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    InspectionResultErrors.NotFoundCode);
            });
    }
}
