using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterSupplierDeliveries()
    {
        ForAction<SupplierDeliveriesController>(nameof(SupplierDeliveriesController.GetPagedAsync), "SupplierDeliveries_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<SupplierDeliveriesController>(nameof(SupplierDeliveriesController.GetByIdAsync), "SupplierDeliveries_GetById", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignIdRequired);
            mapping.AddOperationError(404, SupplierDeliveryErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<SupplierDeliveriesController>(nameof(SupplierDeliveriesController.GetLinesPagedAsync), "SupplierDeliveries_GetLinesPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignIdRequired);
            mapping.AddOperationError(404, SupplierDeliveryErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<SupplierDeliveriesController>(nameof(SupplierDeliveriesController.CreateAsync), "SupplierDeliveries_Create", mapping =>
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
                InputCoordinationValidationCodes.InputCampaignDeliveryDateRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired,
                InputCoordinationValidationCodes.SupplierDeliveryCampaignItemIdRequired,
                InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceRequired,
                InputCoordinationValidationCodes.SupplierDeliveryDeliveryReferenceTooLong,
                InputCoordinationValidationCodes.SupplierDeliveryLinesDuplicate,
                InputCoordinationValidationCodes.SupplierDeliveryLinesInvalidValue,
                InputCoordinationValidationCodes.SupplierDeliveryLinesOutOfRange,
                InputCoordinationValidationCodes.SupplierDeliveryLinesRequired,
                InputCoordinationValidationCodes.SupplierDeliveryNoteTooLong,
                InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityOutOfRange,
                InputCoordinationValidationCodes.SupplierDeliveryReceivedQuantityRequired);
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotReadyForPurchase.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, SupplierDeliveryErrors.ExcessDeliveryNoteRequired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, SupplierDeliveryErrors.ExcessReceiptConfirmationRequired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, SupplierDeliveryErrors.ReceivedQuantityMustBePositive.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, SupplierDeliveryErrors.InvalidPriorReceivedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, CampaignItemErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });
    }
}
