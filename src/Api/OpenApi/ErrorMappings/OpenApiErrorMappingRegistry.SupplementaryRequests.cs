using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.SupplementaryRequests.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterSupplementaryRequests()
    {
        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.CorrectAsync),
            "SupplementaryRequests_Correct", mapping =>
            {
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplementaryRequestValidationCodes.FieldInvalidValue,
                    SupplementaryRequestValidationCodes.DeliveryDeadlineExceedsExpiry);
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SupplementaryRequestErrors.QuantityExceedsRemainingCode);
                mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, SupplementaryRequestErrors.NotFoundCode);
                mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode,
                    OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                    SupplementaryRequestErrors.AlreadyClosedCode, SupplementaryRequestErrors.EditHasDeliveries.Code);
            });

        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.CloseAsync),
            "SupplementaryRequests_Close", mapping =>
            {
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplementaryRequestValidationCodes.FieldInvalidValue);
                mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, SupplementaryRequestErrors.NotFoundCode);
                mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode,
                    OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                    SupplementaryRequestErrors.AlreadyClosedCode);
            });

        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.CreateAsync), "SupplementaryRequests_Create", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                FulfillmentValidationCodes.ItemIdRequired, SupplementaryRequestValidationCodes.FieldRequired, SupplementaryRequestValidationCodes.FieldInvalidValue,
                SupplementaryRequestValidationCodes.DeliveryDeadlineExceedsExpiry);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SupplementaryRequestErrors.QuantityExceedsRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, MemberOrchardErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                OfferResponseErrors.OrchardNotAvailableCode);
        });

        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.GetByIdAsync), "SupplementaryRequests_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplementaryRequestValidationCodes.FieldRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SupplementaryRequestErrors.NotFoundCode);
        });

        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.GetPagedAsync), "SupplementaryRequests_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
        });
    }
}
