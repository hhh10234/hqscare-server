using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterHarvestGrades()
    {
        // UC-078 Configure Harvest Grades for Variety
        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.GetListAsync),
            expectedOperationId: "HarvestGrades_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.StatusInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.GetByIdAsync),
            expectedOperationId: "HarvestGrades_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.CreateAsync),
            expectedOperationId: "HarvestGrades_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.GradeNameRequired,
                    HarvestGradeValidationCodes.GradeNameTooLong,
                    HarvestGradeValidationCodes.GradeOrderRequired,
                    HarvestGradeValidationCodes.GradeOrderOutOfRange,
                    HarvestGradeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety is retired and cannot be used for new harvest grades.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.LimitExceededCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The maximum limit of 50 harvest grades for this variety in the orchard has been reached.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.DuplicateNameCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade with the specified name already exists for this orchard and variety.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.UpdateAsync),
            expectedOperationId: "HarvestGrades_Update",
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
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.GradeNameRequired,
                    HarvestGradeValidationCodes.GradeNameTooLong,
                    HarvestGradeValidationCodes.GradeOrderRequired,
                    HarvestGradeValidationCodes.GradeOrderOutOfRange,
                    HarvestGradeValidationCodes.DescriptionTooLong,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.DuplicateNameCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade with the specified name already exists for this orchard and variety.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.RetireAsync),
            expectedOperationId: "HarvestGrades_Retire",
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
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.AlreadyRetiredCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade is already retired.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.DeleteAsync),
            expectedOperationId: "HarvestGrades_Delete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.CannotDeleteReferencedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade cannot be deleted because it is referenced by existing harvest records or summary reports.");
            });
    }
}
