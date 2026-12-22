using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterFulfillment()
    {
        ForAction<FulfillmentController>(nameof(FulfillmentController.GetContributionsAsync), "Fulfillment_GetContributions", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                FulfillmentValidationCodes.ContractIdRequired, FulfillmentValidationCodes.ItemIdRequired,
                MemberOrchardValidationCodes.OrchardIdRequired, CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationError(StatusCodes.Status404NotFound, OutputContractErrors.NotFoundCode,
                ErrorPayloadLocation.ErrorCode, "The output contract or filtered item does not exist.");
        });

        ForAction<FulfillmentController>(nameof(FulfillmentController.GetSummaryAsync), "Fulfillment_GetSummary", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                FulfillmentValidationCodes.ContractIdRequired, FulfillmentValidationCodes.ItemIdRequired);
            mapping.AddOperationError(StatusCodes.Status404NotFound, OutputContractErrors.NotFoundCode,
                ErrorPayloadLocation.ErrorCode, "The output contract or filtered item does not exist.");
        });
    }
}
