using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCropSeasonResults()
    {
        ForAction<CropSeasonResultsController>(
            nameof(CropSeasonResultsController.GetAsync),
            expectedOperationId: "CropSeasonResults_Get",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
            });
    }
}
