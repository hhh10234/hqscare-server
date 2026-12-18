using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropCatalog.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCropCatalog()
    {
        ForAction<CropCatalogController>(
            nameof(CropCatalogController.GetFruitTypesAsync), "CropCatalog_GetFruitTypes", mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    CropCatalogValidationCodes.FruitTypeIdRequired,
                    CropCatalogValidationCodes.StatusInvalidValue,
                    CropCatalogValidationCodes.FilterScopeInvalidValue);
            });

        ForAction<CropCatalogController>(
            nameof(CropCatalogController.GetVarietiesAsync), "CropCatalog_GetVarieties", mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    CropCatalogValidationCodes.FruitTypeIdRequired,
                    CropCatalogValidationCodes.StatusInvalidValue,
                    CropCatalogValidationCodes.FilterScopeInvalidValue,
                    CropCatalogValidationCodes.CursorInvalidValue);
            });
    }
}
