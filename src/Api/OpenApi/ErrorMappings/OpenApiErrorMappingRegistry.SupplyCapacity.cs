using HQSCare.Api.Controllers;
using HQSCare.Application.Features.SupplyCapacity.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterSupplyCapacity()
    {
        ForAction<SupplyCapacityController>(nameof(SupplyCapacityController.GetAsync), "SupplyCapacity_Get", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyCapacityValidationCodes.FilterInvalidValue);
        });
    }
}
