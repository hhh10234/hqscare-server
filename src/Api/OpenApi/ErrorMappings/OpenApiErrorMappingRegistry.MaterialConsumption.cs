using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.MaterialConsumption.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterMaterialConsumption()
    {
        ForAction<MaterialConsumptionController>(
            nameof(MaterialConsumptionController.GetAsync),
            expectedOperationId: "MaterialConsumption_Get",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    MaterialConsumptionValidationCodes.OrchardIdRequired,
                    MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue,
                    MaterialConsumptionValidationCodes.ZoneIdInvalidValue,
                    MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue,
                    MaterialConsumptionValidationCodes.FromDateOutOfRange,
                    MaterialConsumptionValidationCodes.ToDateOutOfRange,
                    MaterialConsumptionValidationCodes.ToDateBeforeFromDate,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The inventory item filter is a reusable tool; the report covers consumable materials only.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season filter was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone filter was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The inventory item filter was not found or does not belong to the orchard.");
            });
    }
}
