using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Allocations.Validation;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOfferResponses()
    {
        ForAction<OfferResponsesController>(nameof(OfferResponsesController.CloseRegistrationAsync), "OfferResponses_CloseRegistration", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OfferResponseErrors.RegistrationAlreadyClosedCode, OrchardSupplyRequestErrors.AlreadyClosedCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.GetOrchardAllocationsAsync), "OfferResponses_GetOrchardAllocations", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, AllocationValidationCodes.ResponseInvalidValue);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.RespondToAllocationAsync), "OfferResponses_RespondToAllocation", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, AllocationValidationCodes.ResponseInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OfferResponseErrors.ResponsePeriodEndedCode, OfferResponseErrors.DeclineReasonRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, ContractAllocationErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OfferResponseErrors.NotPendingCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.RespondToSupplementaryAsync), "OfferResponses_RespondToSupplementary", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, AllocationValidationCodes.ResponseInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OfferResponseErrors.ResponsePeriodEndedCode, OfferResponseErrors.DeclineReasonRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SupplementaryRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OfferResponseErrors.NotPendingCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.RequestAdjustmentAsync), "OfferResponses_RequestAdjustment", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, AllocationValidationCodes.AdjustmentInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.InvalidQuantityCode, CommitmentAdjustmentErrors.BelowDeliveredCode,
                CommitmentAdjustmentErrors.TextRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.NoAcceptedAllocationCode, CommitmentAdjustmentErrors.PendingExistsCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.GetContractAllocationsAsync), "OfferResponses_GetContractAllocations", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.GetAdjustmentsAsync), "OfferResponses_GetAdjustments", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<OfferResponsesController>(nameof(OfferResponsesController.DecideAdjustmentAsync), "OfferResponses_DecideAdjustment", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, AllocationValidationCodes.AdjustmentInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.BelowDeliveredCode, CommitmentAdjustmentErrors.TextRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.NotPendingCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
    }
}
