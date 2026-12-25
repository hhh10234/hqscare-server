using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.BuyerShipments.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterBuyerShipments()
    {
        ForAction<BuyerShipmentsController>(nameof(BuyerShipmentsController.GetProposalAsync), "BuyerShipments_GetProposal", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<BuyerShipmentsController>(nameof(BuyerShipmentsController.GetListAsync), "BuyerShipments_GetList", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<BuyerShipmentsController>(nameof(BuyerShipmentsController.RecordAsync), "BuyerShipments_Record", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, BuyerShipmentValidationCodes.ShipmentInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, BuyerShipmentErrors.LinesInvalidCode,
                BuyerShipmentErrors.ExceedsUnshippedCode,
                BuyerShipmentErrors.DateInvalidCode,
                AttachmentErrors.InvalidUploadPurposeCode,
                AttachmentErrors.UploadExpiredCode,
                AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode,
                AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, BuyerShipmentErrors.CodeAlreadyExistsCode,
                BuyerShipmentErrors.AboveToleranceCode,
                OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode,
                AttachmentErrors.UploadConflictCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<BuyerShipmentsController>(nameof(BuyerShipmentsController.RecordReturnAsync), "BuyerShipments_RecordReturn", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, BuyerShipmentValidationCodes.ReturnInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, BuyerShipmentErrors.ReturnPeriodEndedCode,
                BuyerShipmentErrors.DateInvalidCode,
                BuyerShipmentErrors.LinesInvalidCode,
                BuyerShipmentErrors.ReturnExceedsShippedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode,
                BuyerShipmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code);
        });
    }
}
