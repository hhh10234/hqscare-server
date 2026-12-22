using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOrchardSupplyContributions()
    {
        ForAction<OrchardSupplyContributionsController>(nameof(OrchardSupplyContributionsController.GetPagedAsync), "OrchardSupplyContributions_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                FulfillmentValidationCodes.ItemIdRequired, MemberOrchardValidationCodes.OrchardIdRequired,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                ErrorPayloadLocation.ErrorCode, "The orchard does not exist or is not owned by the authenticated actor.");
        });
    }
}
