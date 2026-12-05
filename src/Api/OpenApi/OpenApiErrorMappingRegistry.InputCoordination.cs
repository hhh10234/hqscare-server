using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInputCoordination()
    {
        ForAction<InputCampaignsController>(nameof(InputCampaignsController.ExportDemandSummaryAsync), "InputCampaigns_ExportDemandSummary", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationError(400, "InputCampaign.CampaignId.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(404, "InputCampaign.NotFound", ErrorPayloadLocation.ErrorCode, "The resource is missing or outside the caller scope.");
        });

        ForAction<CoordinationDocumentsController>(nameof(CoordinationDocumentsController.UploadAsync), "CoordinationDocuments_Upload", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationError(400, CoordinationDocumentValidationCodes.TargetTypeRequired, ErrorPayloadLocation.ValidationErrorItem, "The document target type is required.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetType.InvalidValue", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetId.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.FileName.InvalidFormat", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.Content.OutOfRange", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.InvalidFile", ErrorPayloadLocation.ErrorCode, "The document signature does not match its extension.");
            mapping.AddOperationError(404, "CoordinationDocument.NotFound", ErrorPayloadLocation.ErrorCode, "The resource is missing or outside the caller scope.");
        });

        ForAction<CoordinationDocumentsController>(nameof(CoordinationDocumentsController.DownloadAsync), "CoordinationDocuments_Download", mapping =>
        {
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationError(400, CoordinationDocumentValidationCodes.TargetTypeRequired, ErrorPayloadLocation.ValidationErrorItem, "The document target type is required.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetType.InvalidValue", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetId.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.Id.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(404, "CoordinationDocument.NotFound", ErrorPayloadLocation.ErrorCode, "The resource is missing or outside the caller scope.");
        });

        ForAction<CoordinationDocumentsController>(nameof(CoordinationDocumentsController.GetPagedAsync), "CoordinationDocuments_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationError(400, CoordinationDocumentValidationCodes.TargetTypeRequired, ErrorPayloadLocation.ValidationErrorItem, "The document target type is required.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetType.InvalidValue", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "CoordinationDocument.TargetId.Required", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "Common.PageNumber.OutOfRange", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(400, "Common.PageSize.OutOfRange", ErrorPayloadLocation.ValidationErrorItem, "The document or campaign request field is invalid.");
            mapping.AddOperationError(404, "CoordinationDocument.NotFound", ErrorPayloadLocation.ErrorCode, "The resource is missing or outside the caller scope.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetPagedAsync), "InputCampaigns_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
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
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.GetMinePagedAsync), "InputDemands_GetMinePaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, MemberOrchardErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The target orchard does not belong to the current owner.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.GetPagedAsync), "InputDemands_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputCampaignsController>(nameof(InputCampaignsController.GetDemandSummaryPagedAsync), "InputCampaigns_GetDemandSummaryPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.GetAllocationsPagedAsync), "InputDemands_GetAllocationsPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<SupplierDeliveriesController>(nameof(SupplierDeliveriesController.GetPagedAsync), "SupplierDeliveries_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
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
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
            mapping.AddOperationError(404, SupplierDeliveryErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputHandoversController>(nameof(InputHandoversController.GetPagedAsync), "InputHandovers_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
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
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignModeInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageInvalidValue,
                InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange,
                InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignSearchTermTooLong,
                InputCoordinationValidationCodes.InputCampaignStatusInvalidValue,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired,
                InputCoordinationValidationCodes.InputHandoverIdRequired);
            mapping.AddOperationError(404, InputHandoverErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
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
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired);
            mapping.AddOperationError(400, InputCampaignErrors.CampaignAlreadyClosed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadline.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.RegisterAsync), "InputDemands_Register", mapping =>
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
                InputCoordinationValidationCodes.InputDemandCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired,
                InputCoordinationValidationCodes.InputDemandTargetOrchardIdRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InactiveReference.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.RequestExceedsOfferedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputDemandErrors.DemandAlreadySubmitted.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputDemandErrors.QuantityMustBePositive.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotOpen.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationNotStartedCode, ErrorPayloadLocation.ErrorCode, "The campaign registration start date has not arrived.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationDeadlineExpired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, MemberOrchardErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, CampaignItemErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.InvalidOfferedQuantity.Code, ErrorPayloadLocation.ErrorCode, "A limited campaign must have a positive offered quantity.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.UpdateAsync), "InputDemands_Update", mapping =>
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
                InputCoordinationValidationCodes.InputDemandExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputDemandExpectedVersionRequired,
                InputCoordinationValidationCodes.InputDemandIdRequired,
                InputCoordinationValidationCodes.InputDemandReasonRequired,
                InputCoordinationValidationCodes.InputDemandReasonTooLong,
                InputCoordinationValidationCodes.InputDemandRequestedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputDemandRequestedQuantityRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InactiveReference.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.RequestExceedsOfferedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotOpen.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationNotStartedCode, ErrorPayloadLocation.ErrorCode, "The campaign registration start date has not arrived.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationDeadlineExpired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputDemandErrors.QuantityMustBePositive.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputDemandErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.InvalidOfferedQuantity.Code, ErrorPayloadLocation.ErrorCode, "A limited campaign must have a positive offered quantity.");
        });

        ForAction<InputDemandsController>(nameof(InputDemandsController.WithdrawAsync), "InputDemands_Withdraw", mapping =>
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
                InputCoordinationValidationCodes.InputDemandExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputDemandExpectedVersionRequired,
                InputCoordinationValidationCodes.InputDemandIdRequired,
                InputCoordinationValidationCodes.InputDemandReasonRequired,
                InputCoordinationValidationCodes.InputDemandReasonTooLong);
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotOpen.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationNotStartedCode, ErrorPayloadLocation.ErrorCode, "The campaign registration start date has not arrived.");
            mapping.AddOperationError(400, InputCampaignErrors.RegistrationDeadlineExpired.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputDemandErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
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

        ForAction<InputDemandsController>(nameof(InputDemandsController.SetAllocationsAsync), "InputDemands_SetAllocations", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.ApplyProfile("common-uow-unique-constraint");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                InputCoordinationValidationCodes.InputCampaignAllocationsDuplicate,
                InputCoordinationValidationCodes.InputCampaignAllocationsInvalidValue,
                InputCoordinationValidationCodes.InputCampaignAllocationsOutOfRange,
                InputCoordinationValidationCodes.InputCampaignAllocationsRequired,
                InputCoordinationValidationCodes.InputCampaignBodyInvalidValue,
                InputCoordinationValidationCodes.InputCampaignBodyRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat,
                InputCoordinationValidationCodes.InputCampaignExpectedVersionRequired,
                InputCoordinationValidationCodes.InputCampaignReasonRequired,
                InputCoordinationValidationCodes.InputCampaignReasonTooLong,
                InputCoordinationValidationCodes.InputDemandAllocatedQuantityOutOfRange,
                InputCoordinationValidationCodes.InputDemandAllocatedQuantityRequired,
                InputCoordinationValidationCodes.InputDemandDemandIdRequired);
            mapping.AddOperationError(400, InputCoordinationErrors.InvalidRequest.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCampaignErrors.CampaignNotReadyForPurchase.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputCoordinationErrors.AllocationBelowHandedOverQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, CampaignItemErrors.AllocationExceedsPurchasedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, InputDemandErrors.NegativeAllocatedQuantity.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(400, CampaignItemErrors.ContextResolutionFailed.Code, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
            mapping.AddOperationError(404, InputCampaignErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, "The request violates the FE-01 operation contract.");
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
