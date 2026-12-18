using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterContractCommitments()
    {
        ForAction<ContractCommitmentsController>(nameof(ContractCommitmentsController.GetPagedAsync), "ContractCommitments_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                FulfillmentValidationCodes.ItemIdRequired, MemberOrchardValidationCodes.OrchardIdRequired, CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<ContractCommitmentsController>(nameof(ContractCommitmentsController.GetSummaryAsync), "ContractCommitments_GetSummary", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired, FulfillmentValidationCodes.ItemIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });
    }
}
