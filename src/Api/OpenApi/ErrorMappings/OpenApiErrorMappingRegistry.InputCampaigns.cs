using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInputCampaigns()
    {
        ForAction<InputCampaignsController>(nameof(InputCampaignsController.ExportDemandSummaryAsync), "InputCampaigns_ExportDemandSummary", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationError(400, "InputCampaign.CampaignId.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(404, "InputCampaign.NotFound", ErrorPayloadLocation.ErrorCode, "The resource is missing or outside the caller scope.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetPagedAsync), "InputCampaigns_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetByIdAsync), "InputCampaigns_GetById", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetItemsPagedAsync), "InputCampaigns_GetItemsPaged", mapping =>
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

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetDemandSummaryPagedAsync), "InputCampaigns_GetDemandSummaryPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.UpdateDraftAsync), "InputCampaigns_UpdateDraft", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                ProductUnitErrors.InvalidConfiguration.Code);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignNameRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignNameTooLong,
                InputCoordinationValidationCodes.InputCampaignDeliveryWindowNoteTooLong,
                InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceOutOfRange,
                InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceRequired,
                InputCoordinationValidationCodes.InputCampaignInputProductIdRequired,
                InputCoordinationValidationCodes.InputCampaignItemsDuplicate,
                InputCoordinationValidationCodes.InputCampaignItemsInvalidValue,
                InputCoordinationValidationCodes.InputCampaignItemsOutOfRange,
                InputCoordinationValidationCodes.InputCampaignItemsRequired,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignNotesTooLong,
                InputCoordinationValidationCodes.InputCampaignOfferedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputCampaignRegistrationDeadlineRequired,
                InputCoordinationValidationCodes.RegistrationStartDateRequired,
                InputCoordinationValidationCodes.RegistrationStartDateOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSupplierArrangementRequired,
                InputCoordinationValidationCodes.InputCampaignSupplierArrangementTooLong,
                InputCoordinationValidationCodes.InputCampaignUnitIdRequired,
                InputCoordinationValidationCodes.InputCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, InputCampaignErrors.NotFoundCode, InputProductErrors.NotFoundCode, UnitErrors.NotFoundCode);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode,
                InputCoordinationErrors.InvalidRequest.Code,
                InputCampaignErrors.CampaignAlreadyClosed.Code,
                InputCampaignErrors.InvalidOfferedQuantity.Code, InputCampaignErrors.InvalidRegistrationPeriodCode,
                InputCoordinationErrors.InactiveReference.Code);
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.DeleteDraftAsync), "InputCampaigns_DeleteDraft", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, InputCampaignErrors.NotFoundCode);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode,
                InputCampaignErrors.CampaignAlreadyClosed.Code);
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.CloseRegistrationAsync), "InputCampaigns_CloseRegistration", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat, InputCoordinationValidationCodes.InputCampaignReasonRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, InputCampaignErrors.NotFoundCode);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode,
                InputCampaignErrors.CampaignNotOpen.Code);
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.CancelAsync), "InputCampaigns_Cancel", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat, InputCoordinationValidationCodes.InputCampaignReasonRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, InputCampaignErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, InputCampaignErrors.CancellationNotAllowed.Code);
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.CreateAsync), "InputCampaigns_Create", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                ProductUnitErrors.InvalidConfiguration.Code);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignNameRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignNameTooLong,
                InputCoordinationValidationCodes.InputCampaignDeliveryWindowNoteTooLong,
                InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceOutOfRange,
                InputCoordinationValidationCodes.InputCampaignEstimatedUnitPriceRequired,
                InputCoordinationValidationCodes.InputCampaignInputProductIdRequired,
                InputCoordinationValidationCodes.InputCampaignItemsDuplicate,
                InputCoordinationValidationCodes.InputCampaignItemsInvalidValue,
                InputCoordinationValidationCodes.InputCampaignItemsOutOfRange,
                InputCoordinationValidationCodes.InputCampaignItemsRequired,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignNotesTooLong,
                InputCoordinationValidationCodes.InputCampaignOfferedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputCampaignRegistrationDeadlineRequired,
                InputCoordinationValidationCodes.RegistrationStartDateRequired,
                InputCoordinationValidationCodes.RegistrationStartDateOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSupplierArrangementRequired,
                InputCoordinationValidationCodes.InputCampaignSupplierArrangementTooLong,
                InputCoordinationValidationCodes.InputCampaignUnitIdRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.InactiveReference.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.InvalidOfferedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignAlreadyClosed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputProductErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The input product does not exist.");
            mapping.AddOperationError(404, UnitErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The unit does not exist.");
            mapping.AddOperationError(400, InputCampaignErrors.InvalidRegistrationPeriodCode, ErrorPayloadLocation.ErrorCode, "The registration start date is after the deadline.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.PublishAsync), "InputCampaigns_Publish", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                ProductUnitErrors.InvalidConfiguration.Code);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired);
            mapping.AddOperationError(400, InputCampaignErrors.CampaignAlreadyClosed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadline.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.ConfirmPurchaseAsync), "InputCampaigns_ConfirmPurchase", mapping =>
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
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedDeliveryDateRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired,
                InputCoordinationValidationCodes.InputCampaignItemsDuplicate,
                InputCoordinationValidationCodes.InputCampaignItemsInvalidValue,
                InputCoordinationValidationCodes.InputCampaignItemsOutOfRange,
                InputCoordinationValidationCodes.InputCampaignItemsRequired,
                InputCoordinationValidationCodes.InputCampaignPurchasedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPurchasedQuantityRequired,
                InputCoordinationValidationCodes.InputCampaignSupplierReferenceRequired,
                InputCoordinationValidationCodes.InputCampaignSupplierReferenceTooLong,
                InputCoordinationValidationCodes.InputCampaignUnitPriceOutOfRange,
                InputCoordinationValidationCodes.InputCampaignUnitPriceRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotOpen.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotReadyForPurchase.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, CampaignItemErrors.PurchasedQuantityAndPriceRequired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.ContextResolutionFailed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, CampaignItemErrors.ContextResolutionFailed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, CampaignItemErrors.AllocationExceedsPurchasedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });
    }
}
