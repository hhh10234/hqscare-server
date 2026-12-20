using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOrchardMap()
    {
        // 21. OrchardMap_GetMap (UC-041)
        ForAction<OrchardMapController>(
            nameof(OrchardMapController.GetMapAsync),
            expectedOperationId: "OrchardMap_GetMap",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardMapValidationCodes.LayersInvalidValue,
                    OrchardMapValidationCodes.MinLongitudeRequired,
                    OrchardMapValidationCodes.MinLatitudeRequired,
                    OrchardMapValidationCodes.MaxLongitudeRequired,
                    OrchardMapValidationCodes.MaxLatitudeRequired,
                    OrchardMapValidationCodes.MinLongitudeOutOfRange,
                    OrchardMapValidationCodes.MinLatitudeOutOfRange,
                    OrchardMapValidationCodes.MaxLongitudeOutOfRange,
                    OrchardMapValidationCodes.MaxLatitudeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundForOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The authenticated Orchard Owner has no member orchard assigned.");
            });

        // 31. OrchardMap_Search (UC-042)
        ForAction<OrchardMapController>(
            nameof(OrchardMapController.SearchAsync),
            expectedOperationId: "OrchardMap_Search",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardMapValidationCodes.SearchTermRequired,
                    CommonValidationCodes.SearchTermTooLong,
                    OrchardMapValidationCodes.LifecycleStatusesInvalidValue,
                    OrchardMapValidationCodes.ObjectTypesInvalidValue,
                    CommonValidationCodes.FruitTypeUnsupported);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundForOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The authenticated Orchard Owner has no member orchard assigned.");
            });
    }
}
