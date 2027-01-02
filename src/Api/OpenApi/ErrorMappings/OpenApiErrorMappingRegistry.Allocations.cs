using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Allocations.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterAllocations()
    {
        ForAction<AllocationsController>(nameof(AllocationsController.ApplyAsync), "Allocations_Apply", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                AllocationValidationCodes.PairsRequired, AllocationValidationCodes.PairsInvalidValue, AllocationValidationCodes.ApplyInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ContractAllocationErrors.BelowDeliveredQuantityCode, OfferResponseErrors.RegistrationOpenCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractAllocationErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, ContractAllocationErrors.SnapshotStaleCode, ContractAllocationErrors.ConfirmationRequiredCode,
                OfferResponseErrors.OrchardNotAvailableCode);
        });

        ForAction<AllocationsController>(nameof(AllocationsController.PreviewAsync), "Allocations_Preview", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                AllocationValidationCodes.PairsRequired, AllocationValidationCodes.PairsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ContractAllocationErrors.BelowDeliveredQuantityCode, OfferResponseErrors.RegistrationOpenCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractAllocationErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                OfferResponseErrors.OrchardNotAvailableCode);
        });
    }
}
