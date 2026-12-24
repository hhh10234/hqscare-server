using HQSCare.Api.Controllers;
using HQSCare.Application.Features.HarvestGrades.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterGradeSuggestions()
    {
        ForAction<GradeSuggestionsController>(nameof(GradeSuggestionsController.GetAsync), "GradeSuggestions_Get", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, HarvestGradeValidationCodes.VarietyIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, VarietyErrors.NotFoundCode);
        });
    }
}
