using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInputHandovers()
    {
        ForAction<InputHandoversController>(nameof(InputHandoversController.GetPagedAsync), "InputHandovers_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputHandoverErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, MemberOrchardErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The target orchard does not belong to the current owner.");
        });

        ForAction<InputHandoversController>(nameof(InputHandoversController.GetByIdAsync), "InputHandovers_GetById", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputHandoverIdRequired);
            mapping.AddOperationError(404, InputHandoverErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputHandoversController>(nameof(InputHandoversController.GetLinesPagedAsync), "InputHandovers_GetLinesPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputHandoverIdRequired);
            mapping.AddOperationError(404, InputHandoverErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputHandoversController>(nameof(InputHandoversController.CreateAsync), "InputHandovers_Create", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverDateRequired,
                InputCoordinationValidationCodes.InputHandoverCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputHandoverHandoverCodeRequired,
                InputCoordinationValidationCodes.InputHandoverHandoverCodeTooLong,
                InputCoordinationValidationCodes.InputHandoverHandoverQuantityOutOfRange,
                InputCoordinationValidationCodes.InputHandoverHandoverQuantityRequired,
                InputCoordinationValidationCodes.InputHandoverLinesDuplicate,
                InputCoordinationValidationCodes.InputHandoverLinesInvalidValue,
                InputCoordinationValidationCodes.InputHandoverLinesOutOfRange,
                InputCoordinationValidationCodes.InputHandoverLinesRequired,
                InputCoordinationValidationCodes.InputHandoverNotesTooLong,
                InputCoordinationValidationCodes.InputHandoverTargetOrchardIdRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InactiveReference.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotReadyForPurchase.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.InvalidHandoverStatus.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.HandoverExceedsAllocation.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.HandoverExceedsAvailableStock.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, MemberOrchardErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputHandoversController>(nameof(InputHandoversController.ConfirmAsync), "InputHandovers_Confirm", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputHandoverDiscrepancyReasonTooLong,
                InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionInvalidFormat,
                InputCoordinationValidationCodes.InputHandoverExpectedInventoryVersionRequired,
                InputCoordinationValidationCodes.InputHandoverExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputHandoverExpectedVersionRequired,
                InputCoordinationValidationCodes.InputHandoverHandoverLineIdRequired,
                InputCoordinationValidationCodes.InputHandoverIdRequired,
                InputCoordinationValidationCodes.InputHandoverInventoryItemIdRequired,
                InputCoordinationValidationCodes.InputHandoverLinesDuplicate,
                InputCoordinationValidationCodes.InputHandoverLinesInvalidValue,
                InputCoordinationValidationCodes.InputHandoverLinesOutOfRange,
                InputCoordinationValidationCodes.InputHandoverLinesRequired,
                InputCoordinationValidationCodes.InputHandoverReceivedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputHandoverReceivedQuantityRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.IncompatibleInventoryItem.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.ReceiptOutOfRange.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.InvalidHandoverStatus.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.ReceivedQuantityRequired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputHandoverErrors.DiscrepancyReasonRequired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputHandoverErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InventoryItemErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(409, InputCoordinationErrors.AlreadyConfirmed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });
    }
}
