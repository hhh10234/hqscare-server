using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private static readonly Lazy<OpenApiErrorMappingRegistry> _instanceHolder =
        new(() => new OpenApiErrorMappingRegistry());

    public static OpenApiErrorMappingRegistry Instance => _instanceHolder.Value;

    private readonly Dictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> _mappings = new();

    public IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> Mappings => _mappings;

    private OpenApiErrorMappingRegistry()
    {
        RegisterAll();
    }

    private void RegisterAll()
    {
        RegisterInputCoordination();
        RegisterWorkerPortal();
        RegisterOrchardLayoutEvolution();
        RegisterCooperativeVietGapProtocols();
        RegisterPhiEvidence();

        ForAction<ContractDocumentUploadsController>(nameof(ContractDocumentUploadsController.UploadAsync), "ContractDocumentUploads_Upload", mapping =>
        {
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ValidationErrorCodes.ValidationFailed,
                AttachmentErrors.InvalidUploadPurposeCode, AttachmentErrors.InvalidFileContentCode, AttachmentErrors.UnsupportedFileTypeCode);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, HQSCare.Api.Errors.ApiErrorCodes.InvalidInput);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, AttachmentErrors.UploadConflictCode);
            mapping.AddOperationErrors(413, ErrorPayloadLocation.ErrorCode, HQSCare.Api.Errors.ApiErrorCodes.PayloadTooLarge);
            mapping.AddOperationErrors(415, ErrorPayloadLocation.ErrorCode, HQSCare.Api.Errors.ApiErrorCodes.UnsupportedMediaType);
        });
        ForAction<ContractDocumentUploadsController>(nameof(ContractDocumentUploadsController.GetReceiptAsync), "ContractDocumentUploads_GetReceipt", mapping =>
        {
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, AttachmentErrors.UploadNotFoundCode);
        });
        ForAction<SupplementaryRequestsController>(nameof(SupplementaryRequestsController.CreateAsync), "SupplementaryRequests_Create", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                FulfillmentValidationCodes.ItemIdRequired, SupplementaryRequestValidationCodes.FieldRequired, SupplementaryRequestValidationCodes.FieldInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SupplementaryRequestErrors.QuantityExceedsRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, MemberOrchardErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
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
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.InspectAsync), "DeliveryLots_Inspect", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired, DeliveryLotValidationCodes.FieldInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.InvalidStatusForInspectionCode,
                DeliveryLotErrors.QualityResultRequiredCode, DeliveryLotErrors.MassConservationViolationCode, DeliveryLotErrors.RejectionReasonRequiredCode,
                DeliveryLotErrors.RejectionDispositionRequiredCode, DeliveryLotErrors.DestructionReasonRequiredCode, DeliveryLotErrors.DowngradedPriceMissingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.GetPagedAsync), "DeliveryLots_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldInvalidValue,
                MemberOrchardValidationCodes.OrchardIdRequired, CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.CreateAsync), "DeliveryLots_Create", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                DeliveryLotValidationCodes.FieldRequired, DeliveryLotValidationCodes.FieldInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.CropSeasonVarietyMismatchCode,
                DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuotaCode, DeliveryLotErrors.OrchardNotEligibleForDeliveryCode,
                DeliveryLotErrors.SupplementaryRequestMismatchCode, DeliveryLotErrors.AllocationExceededConfirmationRequiredCode,
                DeliveryLotErrors.HarvestUnitMismatchCode, DeliveryLotErrors.ExceedsHarvestRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode, DeliveryLotErrors.TermsReconfirmationRequiredCode,
                OfferResponseErrors.AllocationNotAcceptedCode, OfferResponseErrors.SupplementaryNotAcceptedCode);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.UpdateAsync), "DeliveryLots_Update", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NoChangesCode,
                DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuotaCode, DeliveryLotErrors.AllocationExceededConfirmationRequiredCode,
                DeliveryLotErrors.ExceedsHarvestRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotEditableCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code, DeliveryLotErrors.TermsReconfirmationRequiredCode);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.CancelAsync), "DeliveryLots_Cancel", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotEditableCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.CorrectInspectionAsync), "DeliveryLots_CorrectInspection", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NoChangesCode, DeliveryLotErrors.QualityResultRequiredCode,
                DeliveryLotErrors.MassConservationViolationCode, DeliveryLotErrors.RejectionReasonRequiredCode,
                DeliveryLotErrors.RejectionDispositionRequiredCode, DeliveryLotErrors.DestructionReasonRequiredCode, DeliveryLotErrors.DowngradedPriceMissingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotInspectedCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        // AMENDMENT-v0.7 §A2: receipt, receipt correction and the owner's response.
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.ReceiveAsync), "DeliveryLots_Receive", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired, DeliveryLotValidationCodes.FieldInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.ReceivedQuantityInvalidCode,
                DeliveryLotErrors.WeighingNoteRequiredCode, DeliveryLotErrors.ReceiptTextTooLongCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotDeliveredCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.CorrectReceiptAsync), "DeliveryLots_CorrectReceipt", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NoChangesCode, DeliveryLotErrors.ReceivedQuantityInvalidCode,
                DeliveryLotErrors.WeighingNoteRequiredCode, DeliveryLotErrors.ReceiptTextTooLongCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotReceivedCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.RespondToReceiptAsync), "DeliveryLots_RespondToReceipt", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.ReceiptDisputeReasonRequiredCode, DeliveryLotErrors.ReceiptTextTooLongCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotReceivedCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<GradeSuggestionsController>(nameof(GradeSuggestionsController.GetAsync), "GradeSuggestions_Get", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, HarvestGradeValidationCodes.VarietyIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, VarietyErrors.NotFoundCode);
        });
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.GetByIdAsync), "DeliveryLots_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
        });
        // AMENDMENT-v0.8 B1-B4.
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
                CommitmentAdjustmentErrors.TextRequiredCode, OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommitmentAdjustmentErrors.NoAcceptedAllocationCode, CommitmentAdjustmentErrors.PendingExistsCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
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
        ForAction<AllocationsController>(nameof(AllocationsController.ApplyAsync), "Allocations_Apply", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                AllocationValidationCodes.PairsRequired, AllocationValidationCodes.PairsInvalidValue, AllocationValidationCodes.ApplyInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ContractAllocationErrors.BelowDeliveredQuantityCode, OfferResponseErrors.RegistrationOpenCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractAllocationErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, ContractAllocationErrors.SnapshotStaleCode, ContractAllocationErrors.ConfirmationRequiredCode);
        });
        ForAction<AllocationsController>(nameof(AllocationsController.PreviewAsync), "Allocations_Preview", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                AllocationValidationCodes.PairsRequired, AllocationValidationCodes.PairsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ContractAllocationErrors.BelowDeliveredQuantityCode, OfferResponseErrors.RegistrationOpenCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractAllocationErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode);
        });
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
        ForAction<CommitmentsController>(nameof(CommitmentsController.ReviseAsync), "Commitments_Revise", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.IdRequired, CommitmentValidationCodes.RowVersionRequired, CommitmentValidationCodes.UpdateInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AlreadyWithdrawnCode, OutputCommitmentErrors.ResponseDeadlineExpiredCode,
                OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, OutputCommitmentErrors.TermsChangedCode,
                OfferResponseErrors.CommitmentRegistrationClosedCode, OfferResponseErrors.CommitmentAllocationAcceptedCode);
        });
        ForAction<CommitmentsController>(nameof(CommitmentsController.ReconfirmAsync), "Commitments_Reconfirm", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.IdRequired, CommitmentValidationCodes.RowVersionRequired, CommitmentValidationCodes.UpdateInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AlreadyWithdrawnCode, OutputCommitmentErrors.ResponseDeadlineExpiredCode,
                OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, OutputCommitmentErrors.TermsChangedCode, OutputCommitmentErrors.NoReconfirmationNeededCode,
                OfferResponseErrors.CommitmentRegistrationClosedCode, OfferResponseErrors.CommitmentAllocationAcceptedCode);
        });
        ForAction<CommitmentsController>(nameof(CommitmentsController.WithdrawAsync), "Commitments_Withdraw", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.IdRequired, CommitmentValidationCodes.RowVersionRequired, CommitmentValidationCodes.UpdateInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AlreadyWithdrawnCode, OutputCommitmentErrors.ResponseDeadlineExpiredCode,
                OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                OfferResponseErrors.CommitmentRegistrationClosedCode, OfferResponseErrors.CommitmentAllocationAcceptedCode);
        });
        ForAction<CommitmentsController>(nameof(CommitmentsController.SubmitAsync), "Commitments_Submit", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.ItemsRequired, CommitmentValidationCodes.ItemsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.ResponseDeadlineExpiredCode,
                OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode,
                OutputCommitmentErrors.NotFoundCode, OutputContractErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AlreadyCommittedCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                OutputCommitmentErrors.TermsChangedCode, OfferResponseErrors.CommitmentRegistrationClosedCode);
        });
        ForAction<CommitmentsController>(nameof(CommitmentsController.GetByIdAsync), "Commitments_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired, CommitmentValidationCodes.IdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
        });
        ForAction<CommitmentsController>(nameof(CommitmentsController.GetPagedAsync), "Commitments_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.SupplyRequestItemIdRequired, CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.UpdateAsync), "SupplyRequests_Update", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue,
                SupplyRequestValidationCodes.NotesTooLong, SupplyRequestValidationCodes.ItemsRequired,
                SupplyRequestValidationCodes.ItemsInvalidValue, SupplyRequestValidationCodes.ResponseDeadlineExceedsDelivery);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.PublishAsync), "SupplyRequests_Publish", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode,
                OrchardSupplyRequestErrors.ResponseDeadlineExpiredCode, SupplyRequestItemErrors.MemberPurchasePriceRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.ChangeAsync), "SupplyRequests_Change", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue,
                SupplyRequestValidationCodes.ReasonRequired, SupplyRequestValidationCodes.ReasonTooLong,
                SupplyRequestValidationCodes.ItemsRequired, SupplyRequestValidationCodes.ItemsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode,
                OrchardSupplyRequestErrors.NoChangesCode, SupplyRequestItemErrors.ResponseDeadlineNotExtendedCode,
                SupplyRequestItemErrors.ResponseDeadlineInPastCode, SupplyRequestItemErrors.ResponseDeadlineExceedsDeliveryCode,
                SupplyRequestItemErrors.DowngradedPriceInvalidCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode, SupplyRequestItemErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.AlreadyClosedCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.CloseAsync), "SupplyRequests_Close", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue,
                SupplyRequestValidationCodes.ReasonRequired, SupplyRequestValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.AlreadyClosedCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.CreateAsync), "SupplyRequests_Create", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                SupplyRequestValidationCodes.RequestCodeRequired, SupplyRequestValidationCodes.RequestCodeTooLong,
                SupplyRequestValidationCodes.NotesTooLong, SupplyRequestValidationCodes.ItemsRequired,
                SupplyRequestValidationCodes.ItemsInvalidValue, SupplyRequestValidationCodes.ResponseDeadlineExceedsDelivery);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, CommonErrors.UniqueConstraintViolation.Code);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.GetByIdAsync), "SupplyRequests_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
        });
        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.GetPagedAsync), "SupplyRequests_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.StatusInvalidValue,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.CreateAsync), "OutputContracts_Create", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                OutputContractValidationCodes.ContractCodeRequired, OutputContractValidationCodes.ContractCodeTooLong,
                OutputContractValidationCodes.BuyerNameRequired, OutputContractValidationCodes.BuyerNameTooLong,
                OutputContractValidationCodes.SigningDateRequired, OutputContractValidationCodes.ExpiryDateRequired,
                OutputContractValidationCodes.ExpiryDatePrecedesSigning, OutputContractValidationCodes.ItemsRequired,
                OutputContractValidationCodes.NotesTooLong, OutputContractValidationCodes.ItemsRequiredField,
                OutputContractValidationCodes.ItemsInvalidValue, OutputContractValidationCodes.DeliveryDeadlineInPast,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, AttachmentErrors.InvalidUploadPurposeCode,
                AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode,
                FruitTypeErrors.NotFoundCode, UnitErrors.NotFoundCode, VarietyErrors.NotFoundCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.CodeAlreadyExistsCode,
                CommonErrors.ConcurrencyConflict.Code, AttachmentErrors.UploadConflictCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.GetByIdAsync), "OutputContracts_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.CompleteAsync), "OutputContracts_Complete", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                OutputContractValidationCodes.RowVersionRequired, OutputContractValidationCodes.HandoverDateRequired,
                OutputContractValidationCodes.HandoverDateInFuture, OutputContractValidationCodes.BuyerDeliveriesRequired,
                OutputContractValidationCodes.BuyerDeliveriesInvalidValue, OutputContractValidationCodes.FinalUploadIdsRequired,
                OutputContractValidationCodes.FinalUploadIdsInvalidValue, OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractCompletionConditionsNotMetCode,
                OutputContractErrors.BuyerDeliveryExceedsAcceptedQuantityCode, OutputContractErrors.FinalHandoverDocumentRequiredCode,
                AttachmentErrors.InvalidUploadPurposeCode, AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, AttachmentErrors.UploadConflictCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.CloseShortAsync), "OutputContracts_CloseShort", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                OutputContractValidationCodes.RowVersionRequired, OutputContractValidationCodes.ReasonRequired, OutputContractValidationCodes.ReasonTooLong,
                OutputContractValidationCodes.HandoverDateRequired, OutputContractValidationCodes.HandoverDateInFuture,
                OutputContractValidationCodes.BuyerDeliveriesRequired, OutputContractValidationCodes.BuyerDeliveriesInvalidValue,
                OutputContractValidationCodes.FinalUploadIdsInvalidValue, OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.DeliveryLotAwaitingInspectionCode,
                OutputContractErrors.BuyerDeliveriesMismatchCode, OutputContractErrors.BuyerDeliveryExceedsAcceptedQuantityCode,
                AttachmentErrors.InvalidUploadPurposeCode, AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, AttachmentErrors.UploadConflictCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.CancelAsync), "OutputContracts_Cancel", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                OutputContractValidationCodes.RowVersionRequired, OutputContractValidationCodes.ReasonRequired, OutputContractValidationCodes.ReasonTooLong);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                OutputContractErrors.ContractHasDeliveryLotsCode, CommonErrors.ConcurrencyConflict.Code);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.UpdateAsync), "OutputContracts_Update", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                OutputContractValidationCodes.RowVersionRequired, OutputContractValidationCodes.ReasonRequired, OutputContractValidationCodes.ReasonTooLong,
                OutputContractValidationCodes.BuyerNameRequired, OutputContractValidationCodes.BuyerNameTooLong,
                OutputContractValidationCodes.SigningDateRequired, OutputContractValidationCodes.ExpiryDateRequired,
                OutputContractValidationCodes.ExpiryDatePrecedesSigning, OutputContractValidationCodes.ItemsRequired,
                OutputContractValidationCodes.NotesTooLong, OutputContractValidationCodes.ItemsRequiredField,
                OutputContractValidationCodes.ItemsInvalidValue, OutputContractValidationCodes.DeliveryDeadlineInPast,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NoChangesCode, ContractItemErrors.RequiredBelowAcceptedCode,
                AttachmentErrors.InvalidUploadPurposeCode, AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractItemErrors.NotFoundCode,
                FruitTypeErrors.NotFoundCode, UnitErrors.NotFoundCode, VarietyErrors.NotFoundCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                ContractItemErrors.InUseCode, CommonErrors.ConcurrencyConflict.Code, AttachmentErrors.UploadConflictCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.GetAmendmentsAsync), "OutputContracts_GetAmendments", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.GetAttachmentsAsync), "OutputContracts_GetAttachments", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });
        ForAction<OutputContractsController>(nameof(OutputContractsController.GetAttachmentContentAsync), "OutputContracts_GetAttachmentContent", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                FulfillmentValidationCodes.AttachmentIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, AttachmentErrors.NotFoundCode, AttachmentErrors.ContentNotFoundCode);
        });
        ForAction<OrchardSupplyContributionsController>(nameof(OrchardSupplyContributionsController.GetPagedAsync), "OrchardSupplyContributions_GetPaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                FulfillmentValidationCodes.ItemIdRequired, MemberOrchardValidationCodes.OrchardIdRequired,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                ErrorPayloadLocation.ErrorCode, "The orchard does not exist or is not owned by the authenticated actor.");
        });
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

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetPagedAsync),
            expectedOperationId: "MemberOrchards_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    MemberOrchardValidationCodes.StatusInvalidValue);
            });

        ForAction<UnitsController>(
            nameof(UnitsController.GetPagedAsync),
            expectedOperationId: "Units_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    UnitValidationCodes.StatusInvalidValue);

            });

        ForAction<UnitsController>(
            nameof(UnitsController.GetByIdAsync),
            expectedOperationId: "Units_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");

            });

        ForAction<UnitsController>(
            nameof(UnitsController.CreateAsync),
            expectedOperationId: "Units_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.CodeRequired,
                    UnitValidationCodes.CodeTooLong,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<UnitsController>(
            nameof(UnitsController.GetNameOptionsAsync),
            expectedOperationId: "Units_GetNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    UnitValidationCodes.StatusInvalidValue);
            });

        ForAction<UnitsController>(
            nameof(UnitsController.CreateByNameAsync),
            expectedOperationId: "Units_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.CodeAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The internally assigned code conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The requested name conflicts with an existing unit.");
            });

        ForAction<UnitsController>(
            nameof(UnitsController.UpdateAsync),
            expectedOperationId: "Units_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.IdRequired,
                    UnitValidationCodes.NameRequired,
                    UnitValidationCodes.NameTooLong,
                    UnitValidationCodes.DescriptionTooLong,
                    UnitValidationCodes.RowVersionRequired,
                    UnitValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<UnitsController>(
            nameof(UnitsController.UpdateStatusAsync),
            expectedOperationId: "Units_UpdateStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UnitValidationCodes.IdRequired,
                    UnitValidationCodes.IsActiveRequired,
                    UnitValidationCodes.RowVersionRequired,
                    UnitValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UnitErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing unit.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.GetPagedAsync),
            expectedOperationId: "Varieties_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    VarietyValidationCodes.StatusInvalidValue,
                    VarietyValidationCodes.FruitTypeIdRequired);

            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.GetNameOptionsAsync),
            expectedOperationId: "Varieties_GetNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    VarietyValidationCodes.StatusInvalidValue,
                    VarietyValidationCodes.FruitTypeIdRequired);
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.CreateByNameAsync),
            expectedOperationId: "Varieties_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.FruitTypeIdRequired,
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.NameInvalidUnicode,
                    VarietyValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.GetByIdAsync),
            expectedOperationId: "Varieties_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");

            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.CreateAsync),
            expectedOperationId: "Varieties_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.FruitTypeIdRequired,
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.NameInvalidUnicode,
                    VarietyValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.UpdateAsync),
            expectedOperationId: "Varieties_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.IdRequired,
                    VarietyValidationCodes.NameRequired,
                    VarietyValidationCodes.NameTooLong,
                    VarietyValidationCodes.NameInvalidUnicode,
                    VarietyValidationCodes.DescriptionTooLong,
                    VarietyValidationCodes.RowVersionRequired,
                    VarietyValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<VarietiesController>(
            nameof(VarietiesController.UpdateStatusAsync),
            expectedOperationId: "Varieties_UpdateStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyValidationCodes.IdRequired,
                    VarietyValidationCodes.IsActiveRequired,
                    VarietyValidationCodes.RowVersionRequired,
                    VarietyValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing variety.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.GetPagedAsync),
            expectedOperationId: "FruitTypes_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    FruitTypeValidationCodes.StatusInvalidValue);

            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.GetNameOptionsAsync),
            expectedOperationId: "FruitTypes_GetNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    FruitTypeValidationCodes.StatusInvalidValue);
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.CreateByNameAsync),
            expectedOperationId: "FruitTypes_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.NameInvalidUnicode,
                    FruitTypeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.GetByIdAsync),
            expectedOperationId: "FruitTypes_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");

            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.CreateAsync),
            expectedOperationId: "FruitTypes_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.NameInvalidUnicode,
                    FruitTypeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.UpdateAsync),
            expectedOperationId: "FruitTypes_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.IdRequired,
                    FruitTypeValidationCodes.NameRequired,
                    FruitTypeValidationCodes.NameTooLong,
                    FruitTypeValidationCodes.NameInvalidUnicode,
                    FruitTypeValidationCodes.DescriptionTooLong,
                    FruitTypeValidationCodes.RowVersionRequired,
                    FruitTypeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        ForAction<FruitTypesController>(
            nameof(FruitTypesController.UpdateStatusAsync),
            expectedOperationId: "FruitTypes_UpdateStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    FruitTypeValidationCodes.IdRequired,
                    FruitTypeValidationCodes.IsActiveRequired,
                    FruitTypeValidationCodes.RowVersionRequired,
                    FruitTypeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested fruit type does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, FruitTypeErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The request conflicts with an existing fruit type.");
            });

        // UC-067 Manage Shared Input Product Catalog
        ForAction<InputProductsController>(
            nameof(InputProductsController.GetPagedAsync),
            expectedOperationId: "InputProducts_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.StatusInvalidValue);
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.GetByIdAsync),
            expectedOperationId: "InputProducts_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.CreateAsync),
            expectedOperationId: "InputProducts_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.ProductNameRequired,
                    InputProductValidationCodes.ProductNameTooLong,
                    InputProductValidationCodes.CategoryRequired,
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.PurchasePackageRequired,
                    InputProductValidationCodes.PurchasePackageTooLong,
                    InputProductValidationCodes.BrandTooLong,
                    InputProductValidationCodes.ManufacturerTooLong,
                    InputProductValidationCodes.ActiveIngredientTooLong,
                    InputProductValidationCodes.RegistrationCodeTooLong,
                    InputProductValidationCodes.VietGapPermittedStatusInvalidValue,
                    InputProductValidationCodes.PreHarvestIntervalDaysNegative,
                    InputProductValidationCodes.ReEntryIntervalHoursNegative,
                    InputProductValidationCodes.UsageRestrictionNoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "An input product with the same name and manufacturer already exists.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.UpdateAsync),
            expectedOperationId: "InputProducts_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat,
                    InputProductValidationCodes.ProductNameRequired,
                    InputProductValidationCodes.ProductNameTooLong,
                    InputProductValidationCodes.CategoryRequired,
                    InputProductValidationCodes.CategoryTooLong,
                    InputProductValidationCodes.PurchasePackageRequired,
                    InputProductValidationCodes.PurchasePackageTooLong,
                    InputProductValidationCodes.BrandTooLong,
                    InputProductValidationCodes.ManufacturerTooLong,
                    InputProductValidationCodes.ActiveIngredientTooLong,
                    InputProductValidationCodes.RegistrationCodeTooLong,
                    InputProductValidationCodes.VietGapPermittedStatusInvalidValue,
                    InputProductValidationCodes.PreHarvestIntervalDaysNegative,
                    InputProductValidationCodes.ReEntryIntervalHoursNegative,
                    InputProductValidationCodes.UsageRestrictionNoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.NameAlreadyExistsCode,
                    ErrorPayloadLocation.ErrorCode, "An input product with the same name and manufacturer already exists.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.UpdateStatusAsync),
            expectedOperationId: "InputProducts_UpdateStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.IsActiveRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is already active.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is already retired.");
            });

        ForAction<InputProductsController>(
            nameof(InputProductsController.DeleteAsync),
            expectedOperationId: "InputProducts_Delete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InputProductValidationCodes.IdRequired,
                    InputProductValidationCodes.RowVersionRequired,
                    InputProductValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The requested input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InputProductErrors.InUse.Code,
                    ErrorPayloadLocation.ErrorCode, "The input product is used by campaigns or orchard inventory; retire it instead.");
            });

        // UC-068 Manage Orchard Inventory Items
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetItemsAsync),
            expectedOperationId: "InventoryItems_GetItems",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    InventoryItemValidationCodes.ItemTypeInvalidValue,
                    InventoryItemValidationCodes.StatusInvalidValue,
                    InventoryItemValidationCodes.SortByInvalidValue,
                    CommonValidationCodes.SortDirectionInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetItemAsync),
            expectedOperationId: "InventoryItems_GetItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetMovementsAsync),
            expectedOperationId: "InventoryItems_GetMovements",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    InventoryItemValidationCodes.FromDateOutOfRange,
                    InventoryItemValidationCodes.ToDateOutOfRange,
                    InventoryItemValidationCodes.ToDateBeforeFromDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateItemAsync),
            expectedOperationId: "InventoryItems_CreateItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemTypeRequired,
                    InventoryItemValidationCodes.ItemTypeInvalidValue,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.InputProductIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A reusable tool cannot have a shared product, a purchase package unit or a conversion factor other than 1.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The stock unit or the purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The shared input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.StockUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.InputProductInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The shared input product is inactive and cannot be mapped.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ProductAlreadyMapped.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The shared input product is already mapped to another inventory item of this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The purchase package unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.UpdateItemAsync),
            expectedOperationId: "InventoryItems_UpdateItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.InputProductIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A reusable tool cannot have a shared product, a purchase package unit or a conversion factor other than 1.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The newly selected stock unit or purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The newly mapped shared input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before changing it.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.UnitCannotBeChanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The stock unit cannot change once the item has stock movements.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.StockUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The newly selected stock unit is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.InputProductInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The newly mapped shared input product is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ProductAlreadyMapped.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The shared input product is already mapped to another inventory item of this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ConversionFactorLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The default conversion factor cannot change after the first stock receipt.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The newly selected purchase package unit is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.UpdateItemStatusAsync),
            expectedOperationId: "InventoryItems_UpdateItemStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.IsActiveRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is already active.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.AlreadyRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is already retired.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reactivating would create a second active item with the same name in this orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordMaterialReceiptAsync),
            expectedOperationId: "InventoryItems_RecordMaterialReceipt",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.ReceivedAtRequired,
                    InventoryItemValidationCodes.ReceivedAtOutOfRange,
                    InventoryItemValidationCodes.PackageQuantityRequired,
                    InventoryItemValidationCodes.PackageQuantityOutOfRange,
                    InventoryItemValidationCodes.PackagePriceRequired,
                    InventoryItemValidationCodes.PackagePriceOutOfRange,
                    InventoryItemValidationCodes.SourceTypeRequired,
                    InventoryItemValidationCodes.SourceTypeInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong,
                    InventoryItemValidationCodes.PackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.PackageUnitIdRequired,
                    InventoryItemValidationCodes.QuantityPerPackageRequired,
                    InventoryItemValidationCodes.QuantityPerPackageOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only consumable materials can record stock receipts.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidConversionFactor.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The conversion factor of the inventory item must be greater than zero.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidReceiptPrice.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Package quantity and package price must be greater than zero.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived stock receipt quantity, price, or cost exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The package unit equals the stock unit while the quantity per package is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording receipts.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The selected package unit is inactive.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordToolPurchaseAsync),
            expectedOperationId: "InventoryItems_RecordToolPurchase",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.PurchasedAtRequired,
                    InventoryItemValidationCodes.PurchasedAtOutOfRange,
                    InventoryItemValidationCodes.QuantityRequired,
                    InventoryItemValidationCodes.QuantityOutOfRange,
                    InventoryItemValidationCodes.AmountRequired,
                    InventoryItemValidationCodes.AmountOutOfRange,
                    InventoryItemValidationCodes.NoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only reusable tools can record tool purchases.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidToolQuantity.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool transaction quantity must be a positive integer.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidToolPrice.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool purchase unit price is mandatory and must be non-negative.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ToolPurchaseValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived tool purchase quantity, price, or amount exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording tool purchases.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordStockAdjustmentAsync),
            expectedOperationId: "InventoryItems_RecordStockAdjustment",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.PhysicalQuantityRequired,
                    InventoryItemValidationCodes.PhysicalQuantityOutOfRange,
                    InventoryItemValidationCodes.ReasonRequired,
                    InventoryItemValidationCodes.ReasonInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong,
                    InventoryItemValidationCodes.NoteRequiredForOtherReason);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only consumable materials can record stock adjustments.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.AdjustmentValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived stock adjustment quantity or amount exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.AdjustmentNoChange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical count equals the recorded on-hand quantity; no adjustment is needed.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording stock adjustments.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordToolStatusChangeAsync),
            expectedOperationId: "InventoryItems_RecordToolStatusChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.QuantityRequired,
                    InventoryItemValidationCodes.QuantityOutOfRange,
                    InventoryItemValidationCodes.FromStatusRequired,
                    InventoryItemValidationCodes.FromStatusInvalidValue,
                    InventoryItemValidationCodes.ToStatusRequired,
                    InventoryItemValidationCodes.ToStatusInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only reusable tools can record tool status changes.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested tool status transition is not supported.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InsufficientSourcePool.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The source status pool does not have enough quantity for the requested transition.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ToolStatusValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool status pool quantity exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording tool status changes.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.GetExecutedTasksAsync),
            expectedOperationId: "CareTasks_GetExecutedTasks",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.StatusInvalidValue,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CareTaskValidationCodes.FromDateOutOfRange,
                    CareTaskValidationCodes.ToDateOutOfRange,
                    CareTaskValidationCodes.FromDateGreaterThanToDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.GetLaborCostAsync),
            expectedOperationId: "CareTasks_GetLaborCost",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The care task was not found or does not belong to the orchard.");
            });

        ForAction<CareTasksController>(
            nameof(CareTasksController.RecordLaborCostAsync),
            expectedOperationId: "CareTasks_RecordLaborCost",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.OrchardIdRequired,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    CareTaskValidationCodes.TotalLaborCostRequired,
                    CareTaskValidationCodes.TotalLaborCostOutOfRange,
                    CareTaskValidationCodes.LaborCostNoteTooLong,
                    CareTaskValidationCodes.CorrectionReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.LaborCostCorrectionReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode, "A reason is required when correcting a recorded labor cost.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.LaborCostUnchanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The corrected labor cost and note equal the recorded values.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, CareTaskErrors.InvalidLaborCost.Code,
                    ErrorPayloadLocation.ErrorCode, "The labor cost, note, or correction reason is outside the supported range.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The care task was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, CareTaskErrors.LaborCostNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode, "Labor cost can only be recorded for a completed or verified care task.");
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.GetListAsync),
            expectedOperationId: "OperationalExpenses_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    OperationalExpenseValidationCodes.FromDateOutOfRange,
                    OperationalExpenseValidationCodes.ToDateOutOfRange,
                    OperationalExpenseValidationCodes.ToDateBeforeFromDate,
                    OperationalExpenseValidationCodes.CategoryInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.GetByIdAsync),
            expectedOperationId: "OperationalExpenses_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    OperationalExpenseValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, OperationalExpenseErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The operational expense was not found or does not belong to the orchard.");
            });

        ForAction<OperationalExpensesController>(
            nameof(OperationalExpensesController.CreateAsync),
            expectedOperationId: "OperationalExpenses_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalExpenseValidationCodes.OrchardIdRequired,
                    OperationalExpenseValidationCodes.ExpenseDateRequired,
                    OperationalExpenseValidationCodes.AmountRequired,
                    OperationalExpenseValidationCodes.AmountOutOfRange,
                    OperationalExpenseValidationCodes.CategoryRequired,
                    OperationalExpenseValidationCodes.CategoryInvalidValue,
                    OperationalExpenseValidationCodes.NoteTooLong,
                    OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue,
                    OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related care task was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The related crop season was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, OperationalExpenseErrors.RelatedCareTaskCancelled.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The related care task is cancelled.");
            });

        ForAction<OperationalCostSummaryController>(
            nameof(OperationalCostSummaryController.GetAsync),
            expectedOperationId: "OperationalCostSummary_Get",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    OperationalCostSummaryValidationCodes.OrchardIdRequired,
                    OperationalCostSummaryValidationCodes.ScopeRequired,
                    OperationalCostSummaryValidationCodes.ScopeInvalidValue,
                    OperationalCostSummaryValidationCodes.TargetIdInvalidValue,
                    OperationalCostSummaryValidationCodes.FromDateRequired,
                    OperationalCostSummaryValidationCodes.ToDateRequired,
                    OperationalCostSummaryValidationCodes.FromDateOutOfRange,
                    OperationalCostSummaryValidationCodes.ToDateOutOfRange,
                    OperationalCostSummaryValidationCodes.ToDateBeforeFromDate,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target care task was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target crop season was not found or does not belong to the orchard.");
            });

        ForAction<MaterialConsumptionController>(
            nameof(MaterialConsumptionController.GetAsync),
            expectedOperationId: "MaterialConsumption_Get",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    MaterialConsumptionValidationCodes.OrchardIdRequired,
                    MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue,
                    MaterialConsumptionValidationCodes.ZoneIdInvalidValue,
                    MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue,
                    MaterialConsumptionValidationCodes.FromDateOutOfRange,
                    MaterialConsumptionValidationCodes.ToDateOutOfRange,
                    MaterialConsumptionValidationCodes.ToDateBeforeFromDate,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The inventory item filter is a reusable tool; the report covers consumable materials only.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season filter was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone filter was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The inventory item filter was not found or does not belong to the orchard.");
            });

        // UC-078 Configure Harvest Grades for Variety
        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.GetListAsync),
            expectedOperationId: "HarvestGrades_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.StatusInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.GetByIdAsync),
            expectedOperationId: "HarvestGrades_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.CreateAsync),
            expectedOperationId: "HarvestGrades_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.GradeNameRequired,
                    HarvestGradeValidationCodes.GradeNameTooLong,
                    HarvestGradeValidationCodes.GradeOrderRequired,
                    HarvestGradeValidationCodes.GradeOrderOutOfRange,
                    HarvestGradeValidationCodes.DescriptionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety is retired and cannot be used for new harvest grades.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.LimitExceededCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The maximum limit of 50 harvest grades for this variety in the orchard has been reached.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.DuplicateNameCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade with the specified name already exists for this orchard and variety.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.UpdateAsync),
            expectedOperationId: "HarvestGrades_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.GradeNameRequired,
                    HarvestGradeValidationCodes.GradeNameTooLong,
                    HarvestGradeValidationCodes.GradeOrderRequired,
                    HarvestGradeValidationCodes.GradeOrderOutOfRange,
                    HarvestGradeValidationCodes.DescriptionTooLong,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.DuplicateNameCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade with the specified name already exists for this orchard and variety.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.RetireAsync),
            expectedOperationId: "HarvestGrades_Retire",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.AlreadyRetiredCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade is already retired.");
            });

        ForAction<HarvestGradesController>(
            nameof(HarvestGradesController.DeleteAsync),
            expectedOperationId: "HarvestGrades_Delete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    HarvestGradeValidationCodes.OrchardIdRequired,
                    HarvestGradeValidationCodes.VarietyIdRequired,
                    HarvestGradeValidationCodes.IdRequired,
                    HarvestGradeValidationCodes.RowVersionRequired,
                    HarvestGradeValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The fruit variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade was not found or does not belong to the variety and orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, HarvestGradeErrors.CannotDeleteReferencedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest grade cannot be deleted because it is referenced by existing harvest records or summary reports.");
            });

        // UC-079 Record Harvest
        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.GetListAsync),
            expectedOperationId: "HarvestRecords_GetList",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.GetByIdAsync),
            expectedOperationId: "HarvestRecords_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestRecordErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest record was not found or does not belong to the crop season.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.CreateAsync),
            expectedOperationId: "HarvestRecords_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.HarvestDateRequired,
                    HarvestRecordValidationCodes.HarvestDateInFuture,
                    HarvestRecordValidationCodes.MeasurementUnitIdRequired,
                    HarvestRecordValidationCodes.EnteredQuantityRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesTooMany,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate,
                    HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    HarvestRecordErrors.HarvestDateBeforeSeasonStartCode,
                    HarvestRecordErrors.InvalidMassUnitCode,
                    HarvestRecordErrors.EnteredQuantityMustBePositiveCode,
                    HarvestRecordErrors.EnteredQuantityScaleExceededCode,
                    HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.NormalizedQuantityOverflowCode,
                    HarvestRecordErrors.GradeQuantityMustBePositiveCode,
                    HarvestRecordErrors.GradeQuantityScaleExceededCode,
                    HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode,
                    HarvestRecordErrors.DiscardedQuantityScaleExceededCode,
                    HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.AccumulationOverflowCode,
                    HarvestRecordErrors.ExceedsTotalHarvestedCode,
                    HarvestRecordErrors.GradeVarietyMismatchCode,
                    HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade was not found or does not belong to the orchard of the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.SeasonClosedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season is closed; only corrections of existing harvest records are allowed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.MeasurementUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit is inactive and cannot be selected for new harvest data.");
            });

        ForAction<HarvestRecordsController>(
            nameof(HarvestRecordsController.CorrectAsync),
            expectedOperationId: "HarvestRecords_Correct",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    HarvestRecordValidationCodes.CropSeasonIdRequired,
                    HarvestRecordValidationCodes.IdRequired,
                    HarvestRecordValidationCodes.MeasurementUnitIdRequired,
                    HarvestRecordValidationCodes.EnteredQuantityRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesTooMany,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired,
                    HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate,
                    HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired,
                    HarvestRecordValidationCodes.CorrectionReasonRequired,
                    HarvestRecordValidationCodes.CorrectionReasonTooLong,
                    HarvestRecordValidationCodes.RowVersionRequired,
                    HarvestRecordValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    HarvestRecordErrors.InvalidMassUnitCode,
                    HarvestRecordErrors.EnteredQuantityMustBePositiveCode,
                    HarvestRecordErrors.EnteredQuantityScaleExceededCode,
                    HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.NormalizedQuantityOverflowCode,
                    HarvestRecordErrors.GradeQuantityMustBePositiveCode,
                    HarvestRecordErrors.GradeQuantityScaleExceededCode,
                    HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode,
                    HarvestRecordErrors.DiscardedQuantityScaleExceededCode,
                    HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode,
                    HarvestRecordErrors.AccumulationOverflowCode,
                    HarvestRecordErrors.ExceedsTotalHarvestedCode,
                    HarvestRecordErrors.GradeVarietyMismatchCode,
                    HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestRecordErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The harvest record was not found or does not belong to the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    HarvestGradeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "A harvest grade was not found or does not belong to the orchard of the crop season.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.MeasurementUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The measurement unit is inactive and cannot replace the unit of the harvest record.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    HarvestRecordErrors.BelowDeliveredQuantityCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The corrected total in kg is below what the non-cancelled delivery lots of the harvest record already use.");
            });

        ForAction<CropSeasonResultsController>(
            nameof(CropSeasonResultsController.GetAsync),
            expectedOperationId: "CropSeasonResults_Get",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The crop season was not found or does not belong to the authenticated owner.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetMemberOrchardByIdAsync),
            expectedOperationId: "MemberOrchards_GetMemberOrchardById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.UpdateInformationAsync),
            expectedOperationId: "MemberOrchards_UpdateInformation",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.IdRequired,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.OrchardNameRequired,
                    MemberOrchardValidationCodes.OrchardNameTooLong,
                    MemberOrchardValidationCodes.OrchardNameInvalidUnicode,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    OrchardErrors.BoundaryModificationForbidden.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The administrative update includes a boundaryPolygon property.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized orchard name is already in use under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.UpdateStatusAsync),
            expectedOperationId: "MemberOrchards_UpdateStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.IdRequired,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.IsActiveRequired,
                    MemberOrchardValidationCodes.ReasonRequired,
                    MemberOrchardValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.ReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Deactivation requires a non-empty reason.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target member orchard does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested orchard status is already set.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.AlreadyInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested orchard status is already set.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.RegisterMemberOrchardAsync),
            expectedOperationId: "MemberOrchards_RegisterMemberOrchard",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.TargetOwnerIdRequired,
                    MemberOrchardValidationCodes.OrchardNameRequired,
                    MemberOrchardValidationCodes.OrchardNameTooLong,
                    MemberOrchardValidationCodes.OrchardNameInvalidUnicode,
                    MemberOrchardValidationCodes.AddressRequired,
                    MemberOrchardValidationCodes.AddressTooLong,
                    MemberOrchardValidationCodes.ApproximateAreaOutOfRange,
                    MemberOrchardValidationCodes.ContactInformationTooLong);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected orchard owner was not found.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.OwnerInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The selected orchard owner is inactive.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.OwnerAlreadyAssigned.Code,
                    ErrorPayloadLocation.ErrorCode, "The selected owner already has an orchard.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, MemberOrchardErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized orchard name is already in use under the enforced name key.");
            });

        // 1. Users_CreateOrchardOwner
        ForAction<UsersController>(
            nameof(UsersController.CreateOrchardOwnerAsync),
            expectedOperationId: "Users_CreateOrchardOwner",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.UsernameRequired,
                    UserValidationCodes.UsernameTooShort,
                    UserValidationCodes.UsernameTooLong,
                    UserValidationCodes.UsernameInvalidFormat,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.PasswordRequired,
                    UserValidationCodes.PasswordTooShort,
                    UserValidationCodes.PasswordMissingUppercase,
                    UserValidationCodes.PasswordMissingLowercase,
                    UserValidationCodes.PasswordMissingDigit,
                    UserValidationCodes.PasswordMissingSpecialChar);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.UsernameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this username already exists.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this email address already exists.");
            });

        // 2. Auth_Login
        ForAction<AuthController>(
            nameof(AuthController.LoginAsync),
            expectedOperationId: "Auth_Login",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdentifierRequired,
                    UserValidationCodes.IdentifierTooShort,
                    UserValidationCodes.IdentifierTooLong,
                    UserValidationCodes.IdentifierInvalidFormat,
                    UserValidationCodes.PasswordRequired);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    UserErrors.InvalidCredentials.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Authentication failed due to incorrect username or password combination.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLockedTemporarilyCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Consecutive failed login attempts reached or exceeded the configured lockout threshold.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "User account has isActive = false set administratively.");
            });

        // 3. Auth_RefreshToken
        ForAction<AuthController>(
            nameof(AuthController.RefreshTokenAsync),
            expectedOperationId: "Auth_RefreshToken",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    AuthValidationCodes.RefreshTokenRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Body parameter refreshToken is null, empty, or whitespace.");
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.InvalidRefreshToken.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Refresh token is not found, expired, or invalidated by user-wide revocation or session logout (distinct from token reuse).");
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.RefreshTokenReused.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A revoked or previously used refresh token was presented, indicating potential token theft.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.AccountLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "User account has isActive = false set administratively.");
            });

        // 4. Auth_Logout
        ForAction<AuthController>(
            nameof(AuthController.LogoutAsync),
            expectedOperationId: "Auth_Logout",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    AuthValidationCodes.RefreshTokenRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Body parameter refreshToken is null, empty, or whitespace.");
            });

        // 4b. Auth_RequestPasswordReset
        ForAction<AuthController>(
            nameof(AuthController.RequestPasswordResetAsync),
            expectedOperationId: "Auth_RequestPasswordReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong);
            });

        // 4c. Auth_ConfirmPasswordReset
        ForAction<AuthController>(
            nameof(AuthController.ConfirmAccessResetAsync),
            expectedOperationId: "Auth_ConfirmAccessReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    AuthValidationCodes.AccessResetTokenRequired,
                    AuthValidationCodes.AccessResetTokenInvalidFormat,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar,
                    UserValidationCodes.NewPasswordSameAsCurrent);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.InvalidAccessResetToken.Code,
                    ErrorPayloadLocation.Both,
                    "The link is unknown, expired, already used, replaced, no longer matches the password, or the account is inactive.");
            });

        ForAction<AuthController>(
            nameof(AuthController.ConfirmPasswordResetAsync),
            expectedOperationId: "Auth_ConfirmPasswordReset",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired,
                    UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong,
                    AuthValidationCodes.PasswordResetCodeRequired,
                    AuthValidationCodes.PasswordResetCodeInvalidFormat,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar);
                mapping.AddOperationError(
                    StatusCodes.Status401Unauthorized,
                    AuthErrors.InvalidPasswordResetCode.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The password reset code is invalid, expired, or has exceeded the maximum number of attempts.");
            });

        // 5. Account_GetMyProfile
        ForAction<AccountController>(
            nameof(AccountController.GetMyProfileAsync),
            expectedOperationId: "Account_GetMyProfile",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user profile corresponding to the authenticated user ID was not found.");
            });

        // 6. Account_UpdateProfile
        ForAction<AccountController>(
            nameof(AccountController.UpdateProfileAsync),
            expectedOperationId: "Account_UpdateProfile",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user profile to update was not found in the database.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
            });

        ForAction<AccountController>(
            nameof(AccountController.RequestRecoveryEmailChangeAsync),
            expectedOperationId: "Account_RequestRecoveryEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    UserErrors.EmailAlreadyExists.Code, UserErrors.EmailChangeCooldown.Code);
            });

        ForAction<AccountController>(
            nameof(AccountController.ConfirmRecoveryEmailChangeAsync),
            expectedOperationId: "Account_ConfirmRecoveryEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.RowVersionRequired,
                    UserValidationCodes.CodeRequired, UserValidationCodes.CodeInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.InvalidEmailChangeCode.Code,
                    ErrorPayloadLocation.Both, "The code does not match an active challenge bound to this account, email and version.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email belongs to another account.");
            });

        ForAction<AccountController>(
            nameof(AccountController.RequestEmailVerificationAsync),
            expectedOperationId: "Account_RequestEmailVerification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    UserErrors.EmailAlreadyVerified.Code, UserErrors.EmailVerificationCooldown.Code);
            });

        ForAction<AccountController>(
            nameof(AccountController.ConfirmEmailVerificationAsync),
            expectedOperationId: "Account_ConfirmEmailVerification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-rate-limiting");
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.RowVersionRequired, UserValidationCodes.CodeRequired, UserValidationCodes.CodeInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.InvalidEmailVerificationCode.Code,
                    ErrorPayloadLocation.Both, "The code does not match an active challenge bound to this account, its current email and version.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The authenticated user no longer exists.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyVerified.Code,
                    ErrorPayloadLocation.ErrorCode, "The current email is already verified.");
            });

        // 7. Account_ChangePassword
        ForAction<AccountController>(
            nameof(AccountController.ChangePasswordAsync),
            expectedOperationId: "Account_ChangePassword",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.CurrentPasswordRequired,
                    UserValidationCodes.NewPasswordRequired,
                    UserValidationCodes.NewPasswordTooShort,
                    UserValidationCodes.NewPasswordMissingUppercase,
                    UserValidationCodes.NewPasswordMissingLowercase,
                    UserValidationCodes.NewPasswordMissingDigit,
                    UserValidationCodes.NewPasswordMissingSpecialChar,
                    UserValidationCodes.NewPasswordSameAsCurrent);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserErrors.InvalidCurrentPassword.Code,
                    ErrorPayloadLocation.Both,
                    "Password change request where the provided current password does not match the stored hash.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The user record for password change was not found in the database.");
            });

        ForAction<UsersController>(
            nameof(UsersController.GetOrchardOwnersPagedAsync),
            expectedOperationId: "Users_GetOrchardOwnersPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        ForAction<UsersController>(
            nameof(UsersController.GetOrchardOwnerByIdAsync),
            expectedOperationId: "Users_GetOrchardOwnerById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    UserValidationCodes.IdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "User ID route or query parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested user ID does not exist in the database or has been soft-deleted.");
            });

        ForAction<UsersController>(
            nameof(UsersController.ToggleOrchardOwnerStatusAsync),
            expectedOperationId: "Users_ToggleOrchardOwnerStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.IsActiveRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.StatusAlreadySet.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account already has the requested status.");
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to update active status was not found.");
            });

        ForAction<UsersController>(
            nameof(UsersController.ResetOrchardOwnerAccessAsync),
            expectedOperationId: "Users_ResetOrchardOwnerAccess",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.IdentityVerifiedRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden, UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode, "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The target orchard owner was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The account must be activated before access can be reset.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, UserErrors.ContactEmailNotVerified.Code,
                    ErrorPayloadLocation.ErrorCode, "The owner's email is not verified, so no reset link can be sent.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable, UserErrors.AccessResetDeliveryFailed.Code,
                    ErrorPayloadLocation.ErrorCode, "SMTP could not accept the reset email; nothing was changed.");
            });

        ForAction<UsersController>(
            nameof(UsersController.UnlockOrchardOwnerAsync),
            expectedOperationId: "Users_UnlockOrchardOwner",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.ReasonRequired,
                    UserValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to unlock was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.AccountNotLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account is not currently locked.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The account must be activated before it can be unlocked.");
            });

        ForAction<UsersController>(
            nameof(UsersController.RequestOrchardOwnerEmailChangeAsync),
            expectedOperationId: "Users_RequestOrchardOwnerEmailChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired, UserValidationCodes.EmailRequired, UserValidationCodes.EmailInvalidFormat,
                    UserValidationCodes.EmailTooLong, UserValidationCodes.ReasonRequired, UserValidationCodes.ReasonTooLong,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(StatusCodes.Status403Forbidden, UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode, "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The target orchard owner was not found.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.AccountInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The orchard owner account is inactive.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailUnchanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email is already the owner's email.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The requested email belongs to another account.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, UserErrors.EmailChangeCooldown.Code,
                    ErrorPayloadLocation.ErrorCode, "A code was sent for this owner within the cooldown period.");
            });

        ForAction<UsersController>(
            nameof(UsersController.UpdateOrchardOwnerAsync),
            expectedOperationId: "Users_UpdateOrchardOwner",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    UserValidationCodes.IdRequired,
                    UserValidationCodes.FullNameRequired,
                    UserValidationCodes.FullNameTooLong,
                    UserValidationCodes.PhoneNumberRequired,
                    UserValidationCodes.PhoneNumberTooLong,
                    UserValidationCodes.PhoneNumberInvalidFormat,
                    UserValidationCodes.RowVersionRequired);
                mapping.AddOperationError(
                    StatusCodes.Status403Forbidden,
                    UserErrors.CannotModifyNonOrchardOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only orchard owner accounts can be managed via this endpoint.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UserErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The target user ID to update was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    UserErrors.PhoneNumberAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A user with this phone number already exists.");
            });

        ForAction<MemberOrchardsController>(
            nameof(MemberOrchardsController.GetAvailableAsync),
            expectedOperationId: "MemberOrchards_GetAvailable",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // 12. Orchards_GetBoundary
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetBoundaryAsync),
            expectedOperationId: "Orchards_GetBoundary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // 13. Orchards_ConfigureBoundary
        ForAction<OrchardsController>(
            nameof(OrchardsController.ConfigureBoundaryAsync),
            expectedOperationId: "Orchards_ConfigureBoundary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    MemberOrchardValidationCodes.BoundaryRequired,
                    MemberOrchardValidationCodes.BoundaryInvalidFormat,
                    MemberOrchardValidationCodes.RowVersionRequired,
                    MemberOrchardValidationCodes.RowVersionInvalidFormat,
                    MemberOrchardValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The corrected orchard boundary must cover all existing zones.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Orchard must be active to configure boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 14. Orchards_GetZones
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZonesAsync),
            expectedOperationId: "Orchards_GetZones",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZoneNameOptionsAsync),
            expectedOperationId: "Orchards_GetZoneNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // 14b. Orchards_GetAllZones
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetAllZonesAsync),
            expectedOperationId: "Orchards_GetAllZones",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.MapReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard zone dataset exceeds the maximum limit allowed for a complete map read.");
            });

        // 14c. Orchards_GetSpatialSummary (UC-044)
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetSpatialSummaryAsync),
            expectedOperationId: "Orchards_GetSpatialSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.FruitTypeUnsupported);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested variety was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    FruitTypeErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested fruit type was not found.");
            });

        // 15. Orchards_GetZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetZoneAsync),
            expectedOperationId: "Orchards_GetZone",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
            });

        // 16. Orchards_CreateZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.CreateZoneAsync),
            expectedOperationId: "Orchards_CreateZone",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.ZoneNameRequired,
                    ZoneValidationCodes.ZoneNameTooLong,
                    ZoneValidationCodes.ZoneNameInvalidUnicode,
                    ZoneValidationCodes.ZonePolygonRequired,
                    ZoneValidationCodes.ZonePolygonInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.NotWithinOrchardBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon is not within the orchard boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OrchardBoundaryRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard must have a configured boundary before zones can be created or updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.ZoneCodeAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A zone with the specified code already exists in this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.ZoneCodeAllocationFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Unable to allocate a unique zone code after the maximum number of attempts.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OverlapsWithExistingZone.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon overlaps with an existing zone in the member orchard.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, ZoneErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized zone name is already in use in the orchard under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 17. Orchards_UpdateZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.UpdateZoneAsync),
            expectedOperationId: "Orchards_UpdateZone",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.ZoneNameRequired,
                    ZoneValidationCodes.ZoneNameTooLong,
                    ZoneValidationCodes.ZoneNameInvalidUnicode,
                    ZoneValidationCodes.ZonePolygonRequired,
                    ZoneValidationCodes.ZonePolygonInvalidFormat,
                    ZoneValidationCodes.RowVersionRequired,
                    ZoneValidationCodes.RowVersionInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.NotWithinOrchardBoundary.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon is not within the orchard boundary.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    ZoneErrors.DoesNotContainAllPlantingRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The updated zone polygon must continue to contain all existing planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OrchardBoundaryRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard must have a configured boundary before zones can be created or updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.OverlapsWithExistingZone.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone polygon overlaps with an existing zone in the member orchard.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, ZoneErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized zone name is already in use in the orchard under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 18. Orchards_DeleteZone
        ForAction<OrchardsController>(
            nameof(OrchardsController.DeleteZoneAsync),
            expectedOperationId: "Orchards_DeleteZone",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    ZoneValidationCodes.RowVersionRequired,
                    ZoneValidationCodes.RowVersionInvalidFormat,
                    ZoneValidationCodes.OrchardIdRequired,
                    ZoneValidationCodes.ZoneIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.CannotDeleteWithRows.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a zone that contains planting rows.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    ZoneErrors.CannotDeleteWithHistory.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a zone that has associated historical records.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 19. Plants_ChangeStatus (UC-039)
        ForAction<PlantsController>(
            nameof(PlantsController.ChangeStatusAsync),
            expectedOperationId: "Plants_ChangeStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantValidationCodes.IdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.NewStatusRequired,
                    PlantValidationCodes.NewStatusInvalidValue,
                    PlantValidationCodes.EffectiveDateRequired,
                    PlantValidationCodes.ReasonRequired,
                    PlantValidationCodes.ReasonTooLong,
                    PlantValidationCodes.ConfirmedOpenTasksVersionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is earlier than the plant's planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or belongs to another owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CannotChangeTerminalPlant.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant has already ended (Dead, Removed or Ended).");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.OpenTasksNotConfirmedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Open care or corrective tasks target the plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the plant is inactive.");
            });

        // 20. Plants_Replace (UC-040)
        ForAction<PlantsController>(
            nameof(PlantsController.ReplaceAsync),
            expectedOperationId: "Plants_Replace",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantValidationCodes.PlantPositionIdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.RowVersionNotAllowed,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    PlantValidationCodes.ReasonTooLong,
                    PlantValidationCodes.ConfirmedOpenTasksVersionTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.PlantingDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusReasonRequired.Code,
                    ErrorPayloadLocation.Both,
                    "The position still has an active plant and no reason was given for ending it.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the active old plant's planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the date the already-ended old plant ended.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position does not exist or belongs to another owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.NoPlantToReplace.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The position has never had a plant; register a plant instead.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CurrentPlantChanged.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "currentPlantId does not match the position's active plant (or the position has none); reload the position and confirm again.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The variety is retired.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.OpenTasksNotConfirmedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "Open care or corrective tasks target the active old plant and confirmedOpenTasksVersion does not match their current version; the openTasks, openTaskCount and openTasksVersion extensions describe them.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the position is inactive.");
            });

        // 20b. Plants_UpdateInformation (UC-038)
        ForAction<PlantsController>(
            nameof(PlantsController.UpdateInformationAsync),
            expectedOperationId: "Plants_UpdateInformation",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantValidationCodes.IdRequired,
                    PlantValidationCodes.RowVersionRequired,
                    PlantValidationCodes.RowVersionInvalidFormat,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    RegisterPlantsValidationCodes.PlantingDateInFuture,
                    RegisterPlantsValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.PlantingDateInFuture.Code,
                    ErrorPayloadLocation.Both,
                    "The planting date is after today in Vietnam time (UTC+7).");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.StatusEffectiveDateBeforePlantingDate.Code,
                    ErrorPayloadLocation.Both,
                    "The effective date is earlier than the planting date.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate.Code,
                    ErrorPayloadLocation.Both,
                    "The new planting date is earlier than the date the predecessor plant ended.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The specified variety does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantErrors.CannotChangeTerminalPlant.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Terminal plant information cannot be updated.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    VarietyErrors.Inactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The specified variety is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The orchard owning the plant is inactive.");
            });

        // 21. OrchardMap_GetMap (UC-041)
        ForAction<OrchardMapController>(
            nameof(OrchardMapController.GetMapAsync),
            expectedOperationId: "OrchardMap_GetMap",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardMapValidationCodes.LayersInvalidValue,
                    OrchardMapValidationCodes.MinLongitudeRequired,
                    OrchardMapValidationCodes.MinLatitudeRequired,
                    OrchardMapValidationCodes.MaxLongitudeRequired,
                    OrchardMapValidationCodes.MaxLatitudeRequired,
                    OrchardMapValidationCodes.MinLongitudeOutOfRange,
                    OrchardMapValidationCodes.MinLatitudeOutOfRange,
                    OrchardMapValidationCodes.MaxLongitudeOutOfRange,
                    OrchardMapValidationCodes.MaxLatitudeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundForOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The authenticated Orchard Owner has no member orchard assigned.");
            });

        // Notifications_GetNotifications
        ForAction<NotificationsController>(
            nameof(NotificationsController.GetNotificationsAsync),
            expectedOperationId: "Notifications_GetNotifications",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // Notifications_OpenNotification
        ForAction<NotificationsController>(
            nameof(NotificationsController.OpenNotificationAsync),
            expectedOperationId: "Notifications_OpenNotification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    NotificationValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    NotificationErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The notification was not found.");
            });

        // Dashboards_GetOrchardOperationalDashboard
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetOrchardOperationalDashboardAsync),
            expectedOperationId: "Dashboards_GetOrchardOperationalDashboard",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.OrchardNotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "No member orchard was found for the current user.");
            });

        // Dashboards_GetOrchardOperationalIndicator
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetOrchardOperationalIndicatorAsync),
            expectedOperationId: "Dashboards_GetOrchardOperationalIndicator",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.IndicatorInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.OrchardNotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "No member orchard was found for the current user.");
            });

        // Dashboards_GetCooperativeCoordinationDashboard
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetCooperativeCoordinationDashboardAsync),
            expectedOperationId: "Dashboards_GetCooperativeCoordinationDashboard",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
            });

        // Dashboards_GetCooperativeCoordinationIndicator
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetCooperativeCoordinationIndicatorAsync),
            expectedOperationId: "Dashboards_GetCooperativeCoordinationIndicator",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.IndicatorInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // Dashboards_GetRecordDetail
        ForAction<DashboardsController>(
            nameof(DashboardsController.GetRecordDetailAsync),
            expectedOperationId: "Dashboards_GetRecordDetail",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    DashboardValidationCodes.RecordTypeInvalid,
                    DashboardValidationCodes.RecordIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    DashboardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested record was not found or is out of scope.");
            });

        // CropSeasons_CompareCropSeasons
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CompareCropSeasonsAsync),
            expectedOperationId: "CropSeasons_CompareCropSeasons",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonComparisonValidationCodes.ZoneIdRequired,
                    CropSeasonComparisonValidationCodes.SeasonIdsRequired,
                    CropSeasonComparisonValidationCodes.MinimumSeasonsRequired,
                    CropSeasonComparisonValidationCodes.MaximumSeasonsExceeded,
                    CropSeasonComparisonValidationCodes.DuplicateSeasonsNotAllowed);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested zone does not exist.");
            });

        // CropSeasons_GetSeasonProductionSummaryPreview
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetSeasonProductionSummaryPreviewAsync),
            expectedOperationId: "CropSeasons_GetSeasonProductionSummaryPreview",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    SeasonProductionSummaryErrors.AlreadyPublishedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The production summary for this season has already been published.");
            });

        // CropSeasons_PublishSeasonProductionSummary
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.PublishSeasonProductionSummaryAsync),
            expectedOperationId: "CropSeasons_PublishSeasonProductionSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    SeasonProductionSummaryErrors.AlreadyPublishedCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The production summary for this season has already been published.");
            });

        // CropSeasons_GetPublishedSeasonProductionSummary
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetPublishedSeasonProductionSummaryAsync),
            expectedOperationId: "CropSeasons_GetPublishedSeasonProductionSummary",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    SeasonProductionSummaryValidationCodes.CropSeasonIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season does not exist.");
            });

        // CropSeasons_Create (UC-047)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.CreateAsync),
            expectedOperationId: "CropSeasons_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.MemberOrchardIdRequired,
                    CropSeasonValidationCodes.ZoneIdRequired,
                    CropSeasonValidationCodes.VarietyIdRequired,
                    CropSeasonValidationCodes.CurrentLifecycleStageIdRequired,
                    CropSeasonValidationCodes.BaselineLifecycleIdRequired,
                    CropSeasonValidationCodes.InitialSeasonalStageIdRequired,
                    CropSeasonValidationCodes.StartDateRequired,
                    CropSeasonValidationCodes.SeasonNameRequired,
                    CropSeasonValidationCodes.SeasonNameTooLong);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NoActivePlantsInZone.Code,
                    CropSeasonErrors.InitialSeasonalStageMismatch.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.CrossOrchardExpense.Code,
                    CropSeasonErrors.SeasonNameRequired.Code,
                    CropSeasonErrors.VarietyMismatch.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.ActiveSeasonAlreadyExists.Code,
                    CropSeasonErrors.ProtocolNotPublished.Code,
                    CropSeasonErrors.ProtocolScopeExcluded.Code);
            });

        // CropSeasons_ApplyCarePlan (UC-048)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.ApplyCarePlanAsync),
            expectedOperationId: "CropSeasons_ApplyCarePlan",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    VarietyLifecycleErrors.SeasonalStagesRequired.Code,
                    CropSeasonErrors.InitialSeasonalStageMismatch.Code,
                    CropSeasonErrors.OneTimeExpectedDateRequired.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.InvalidCareActionInOneTimeDates.Code,
                    CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested baseline variety lifecycle was not found.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.CarePlanAlreadyApplied.Code,
                    CropSeasonErrors.ProtocolNotPublished.Code,
                    CropSeasonErrors.ProtocolScopeExcluded.Code);
            });

        // CropSeasons_ReviewStage (UC-050)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.ReviewStageAsync),
            expectedOperationId: "CropSeasons_ReviewStage",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    CropSeasonValidationCodes.StageIdRequired,
                    CropSeasonValidationCodes.ReviewDateRequired,
                    CropSeasonValidationCodes.ObservationsRequired,
                    CropSeasonValidationCodes.ObservationsTooLong,
                    CropSeasonValidationCodes.DecisionRequired,
                    CropSeasonValidationCodes.DecisionInvalid,
                    CropSeasonValidationCodes.ReasonRequired,
                    CropSeasonValidationCodes.ReasonTooLong,
                    CropSeasonValidationCodes.NextReviewDateRequired,
                    CropSeasonValidationCodes.NextReviewDateInvalid,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.InvalidStageTransition.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.UnfinishedTasksRemain.Code,
                    CropSeasonErrors.BaselineLifecycleRequired.Code,
                    CropSeasonErrors.BaselineLifecycleMismatch.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    CropSeasonErrors.SeasonalStageNotFound.Code,
                    CropSeasonErrors.InvalidCareActionInOneTimeDates.Code,
                    CropSeasonErrors.OneTimeExpectedDateRequired.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.StageNotFound.Code);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CropSeasonErrors.UnresolvedMandatoryObligations.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot transition stage while due mandatory VietGAP obligations remain unresolved.");
            });

        // CropSeasons_AdjustCarePlan (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.AdjustCarePlanAsync),
            expectedOperationId: "CropSeasons_AdjustCarePlan",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    AdjustCarePlanValidationCodes.CareActionIdRequired,
                    AdjustCarePlanValidationCodes.AdjustedRuleRequired,
                    AdjustCarePlanValidationCodes.AdjustedRuleTooLong,
                    AdjustCarePlanValidationCodes.ReasonRequired,
                    AdjustCarePlanValidationCodes.ReasonTooLong,
                    AdjustCarePlanValidationCodes.EffectiveDateRequired,
                    AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive,
                    AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue,
                    AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive,
                    CropSeasonValidationCodes.RowVersionRequired,
                    CropSeasonValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.SeasonNotActive.Code,
                    CropSeasonErrors.LifecycleStageNotFound.Code,
                    CropSeasonErrors.InvalidDates.Code,
                    CropSeasonErrors.AdjustmentReasonRequired.Code,
                    CropSeasonErrors.InvalidAdjustmentPayload.Code,
                    CropSeasonErrors.TargetStageMismatch.Code,
                    CropSeasonErrors.OneTimeDateNotAllowedForRecurring.Code,
                    CropSeasonErrors.InvalidCycleIntervalDays.Code,
                    CropSeasonErrors.CycleIntervalNotAllowedForOneTime.Code,
                    CropSeasonErrors.AdjustmentAlreadyExistsForDate.Code,
                    CropSeasonErrors.AppliedTimestampRequired.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode,
                    CropSeasonErrors.StageNotFound.Code,
                    CropSeasonErrors.CareActionNotFound.Code,
                    VarietyLifecycleErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.BackdatedAdjustmentConflict.Code,
                    CropSeasonErrors.AdjustmentChainBlocked.Code,
                    CropSeasonErrors.AdjustmentBacklogPending.Code,
                    CropSeasonErrors.AdjustmentOrderViolation.Code,
                    CropSeasonErrors.InvalidAdjustmentStatusTransition.Code,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CropSeasonErrors.PendingExceptionAlreadyExists.Code);
            });

        // CropSeasons_GetSeasonalCarePlan (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetSeasonalCarePlanAsync),
            expectedOperationId: "CropSeasons_GetSeasonalCarePlan",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CropSeasonErrors.CarePlanReadLimitExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Care plan overview exceeded the bounded read limit of 200 expected cares.");
            });

        // CropSeasons_GetCarePlanAdjustments (UC-049)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetCarePlanAdjustmentsAsync),
            expectedOperationId: "CropSeasons_GetCarePlanAdjustments",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.IdRequired,
                    AdjustCarePlanValidationCodes.LimitOutOfRange,
                    AdjustCarePlanValidationCodes.CursorInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.NoCarePlanCode);
            });

        // CropSeasons_GetById
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetByIdAsync),
            expectedOperationId: "CropSeasons_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the orchard.");
            });

        // CropSeasons_GetPaged
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetPagedAsync),
            expectedOperationId: "CropSeasons_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CropSeasonValidationCodes.MemberOrchardIdRequired,
                    CropSeasonValidationCodes.ZoneIdRequired,
                    CropSeasonValidationCodes.VarietyIdRequired,
                    CropSeasonValidationCodes.StatusInvalidValue,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested member orchard was not found or does not belong to the current user.");
            });

        // Orchards_GetCareSchedule (UC-051)
        ForAction<OrchardsController>(
            nameof(OrchardsController.GetCareScheduleAsync),
            expectedOperationId: "Orchards_GetCareSchedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.CropSeasonIdInvalid,
                    CommonValidationCodes.ZoneIdInvalid,
                    CommonValidationCodes.StageIdInvalid,
                    CommonValidationCodes.PageNumberInvalid,
                    CommonValidationCodes.PageSizeInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CareScheduleValidationCodes.DateRangeInvalid,
                    CareScheduleValidationCodes.CareTypeInvalid,
                    CareScheduleValidationCodes.StatusInvalid,
                    CareScheduleValidationCodes.OperationalStateInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    CropSeasonErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    CareScheduleErrors.ConsistentReadUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Consistent read snapshot isolation is unavailable.");
            });

        // CropSeasons_GetCareSchedule (UC-051 convenience)
        ForAction<CropSeasonsController>(
            nameof(CropSeasonsController.GetCareScheduleAsync),
            expectedOperationId: "CropSeasons_GetCareSchedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.CropSeasonIdInvalid,
                    CommonValidationCodes.ZoneIdInvalid,
                    CommonValidationCodes.StageIdInvalid,
                    CommonValidationCodes.PageNumberInvalid,
                    CommonValidationCodes.PageSizeInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CareScheduleValidationCodes.DateRangeInvalid,
                    CareScheduleValidationCodes.CareTypeInvalid,
                    CareScheduleValidationCodes.StatusInvalid,
                    CareScheduleValidationCodes.OperationalStateInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CropSeasonErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested crop season was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    CareScheduleErrors.ConsistentReadUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Consistent read snapshot isolation is unavailable.");
            });
        // 22. PlantingRows_GetRows
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetRowsAsync),
            expectedOperationId: "PlantingRows_GetRows",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetNameOptionsAsync),
            expectedOperationId: "PlantingRows_GetNameOptions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired, PlantingRowValidationCodes.ZoneIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong);
                mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The zone was not found or does not belong to the orchard.");
            });

        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.CreateByNameAsync),
            expectedOperationId: "PlantingRows_CreateByName",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired, PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowNameRequired, PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired, PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
                mapping.AddOperationError(StatusCodes.Status400BadRequest, PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode, "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(StatusCodes.Status400BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode, "The planting row is not within the zone polygon.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(StatusCodes.Status404NotFound, ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The zone was not found or does not belong to the orchard.");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode, "A concurrency conflict occurred.");
            });

        // 23. PlantingRows_GetRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.GetRowAsync),
            expectedOperationId: "PlantingRows_GetRow",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
            });

        // 24. PlantingRows_CreateRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.CreateRowAsync),
            expectedOperationId: "PlantingRows_CreateRow",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowNameRequired,
                    PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired,
                    PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row is not within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 25. PlantingRows_UpdateRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.UpdateRowAsync),
            expectedOperationId: "PlantingRows_UpdateRow",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired,
                    PlantingRowValidationCodes.RowNameRequired,
                    PlantingRowValidationCodes.RowNameTooLong,
                    PlantingRowValidationCodes.RowNameInvalidUnicode,
                    PlantingRowValidationCodes.RowLineGeometryRequired,
                    PlantingRowValidationCodes.RowLineGeometryInvalidFormat,
                    PlantingRowValidationCodes.RowVersionRequired,
                    PlantingRowValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.InvalidGeometry.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row geometry is invalid or empty.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantingRowErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row is not within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    PlantingRowErrors.DistanceCalculationFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Geodetic distance calculation failed due to resource or time limit exhaustion.");
                mapping.AddOperationError(StatusCodes.Status409Conflict, PlantingRowErrors.NameAlreadyExists.Code,
                    ErrorPayloadLocation.ErrorCode, "The normalized planting row name is already in use in the zone under the enforced name key.");
            });

        // 26. PlantingRows_DeleteRow
        ForAction<PlantingRowsController>(
            nameof(PlantingRowsController.DeleteRowAsync),
            expectedOperationId: "PlantingRows_DeleteRow",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantingRowValidationCodes.OrchardIdRequired,
                    PlantingRowValidationCodes.ZoneIdRequired,
                    PlantingRowValidationCodes.RowIdRequired,
                    PlantingRowValidationCodes.RowVersionRequired,
                    PlantingRowValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantingRowErrors.CannotDeleteWithPositions.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a planting row that contains plant positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantingRowErrors.CannotDeleteWithHistory.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot delete a planting row that has associated historical records.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 27. PlantPositions_PreviewPositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.PreviewPositionsAsync),
            expectedOperationId: "PlantPositions_PreviewPositions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.ModeInvalid,
                    PlantPositionValidationCodes.CountPositiveRequired,
                    PlantPositionValidationCodes.CountOutOfRange,
                    PlantPositionValidationCodes.PositionCodeOverflow,
                    PlantPositionValidationCodes.AppendRequiresExistingPositions);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotRegenerateWithPlants.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot regenerate positions for a planting row that already has plants.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.RowLengthExhausted.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row length is exhausted and cannot accommodate additional positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ReductionNotSupported.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reducing the number of plant positions on a row is not supported.");
            });

        // 28. PlantPositions_ConfigurePositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.ConfigurePositionsAsync),
            expectedOperationId: "PlantPositions_ConfigurePositions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.ModeInvalid,
                    PlantPositionValidationCodes.CountPositiveRequired,
                    PlantPositionValidationCodes.CountOutOfRange,
                    PlantPositionValidationCodes.PositionCodeOverflow,
                    PlantPositionValidationCodes.LayoutSnapshotTokenRequired,
                    PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat,
                    PlantPositionValidationCodes.AppendRequiresExistingPositions);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.AppendRequiresExistingPositions.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Append mode requires existing positions on the planting row.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.CannotRegenerateWithPlants.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Cannot regenerate positions for a planting row that already has plants.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.LayoutStale.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The layout snapshot is stale due to concurrent modifications.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.RowLengthExhausted.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row length is exhausted and cannot accommodate additional positions.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ReductionNotSupported.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reducing the number of plant positions on a row is not supported.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 29. PlantPositions_CorrectPositionCoordinates
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.CorrectPositionCoordinatesAsync),
            expectedOperationId: "PlantPositions_CorrectPositionCoordinates",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired,
                    PlantPositionValidationCodes.PositionIdRequired,
                    PlantPositionValidationCodes.CoordinatesRequired,
                    PlantPositionValidationCodes.CoordinatesInvalidFormat,
                    PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange,
                    PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange,
                    PlantPositionValidationCodes.RowVersionRequired,
                    PlantPositionValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantPositionErrors.NotWithinZonePolygon.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position coordinates must be within the zone polygon.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position was not found.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    MemberOrchardErrors.OrchardInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard is inactive; its operational data cannot be changed.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position has been modified by another operation.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CommonErrors.ConcurrencyConflict.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A concurrency conflict occurred.");
            });

        // 30. PlantPositions_GetPositions
        ForAction<PlantPositionsController>(
            nameof(PlantPositionsController.GetPositionsAsync),
            expectedOperationId: "PlantPositions_GetPositions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    PlantPositionValidationCodes.OrchardIdRequired,
                    PlantPositionValidationCodes.ZoneIdRequired,
                    PlantPositionValidationCodes.RowIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    ZoneErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The zone was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantingRowErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The planting row was not found or does not belong to the zone.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    PlantPositionErrors.ResourceBudgetExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested operation exceeds the resource budget limit.");
            });

        // 31. OrchardMap_Search (UC-042)
        ForAction<OrchardMapController>(
            nameof(OrchardMapController.SearchAsync),
            expectedOperationId: "OrchardMap_Search",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    OrchardMapValidationCodes.SearchTermRequired,
                    CommonValidationCodes.SearchTermTooLong,
                    OrchardMapValidationCodes.LifecycleStatusesInvalidValue,
                    OrchardMapValidationCodes.ObjectTypesInvalidValue,
                    CommonValidationCodes.FruitTypeUnsupported);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundForOwner.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The authenticated Orchard Owner has no member orchard assigned.");
            });

        // 32. Plants_GetById (UC-043)
        ForAction<PlantsController>(
            nameof(PlantsController.GetByIdAsync),
            expectedOperationId: "Plants_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantValidationCodes.IdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Plant ID route parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant does not exist or does not belong to the authenticated owner's orchard.");
            });

        // 33. Plants_GetPositionHistory (UC-043)
        ForAction<PlantsController>(
            nameof(PlantsController.GetPositionHistoryAsync),
            expectedOperationId: "Plants_GetPositionHistory",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    PlantValidationCodes.PlantPositionIdRequired,
                    ErrorPayloadLocation.ValidationErrorItem,
                    "Plant position ID route parameter is empty (Guid.Empty).");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    PlantPositionErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The plant position does not exist or does not belong to the authenticated owner's orchard.");
            });

        // Plants_RegisterPlants (UC-037)
        ForAction<PlantsController>(
            nameof(PlantsController.RegisterPlantsAsync),
            expectedOperationId: "Plants_RegisterPlants",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    RegisterPlantsValidationCodes.OrchardIdRequired,
                    RegisterPlantsValidationCodes.ModeRequired,
                    RegisterPlantsValidationCodes.PositionIdsRequired,
                    RegisterPlantsValidationCodes.PositionIdsEmpty,
                    RegisterPlantsValidationCodes.PositionIdsOutOfRange,
                    RegisterPlantsValidationCodes.PositionIdsDuplicate,
                    RegisterPlantsValidationCodes.PositionIdsInvalidElement,
                    RegisterPlantsValidationCodes.PositionIdsNotAllowed,
                    RegisterPlantsValidationCodes.ZoneIdRequired,
                    RegisterPlantsValidationCodes.ZoneIdNotAllowed,
                    RegisterPlantsValidationCodes.RowIdRequired,
                    RegisterPlantsValidationCodes.RowIdNotAllowed,
                    PlantValidationCodes.VarietyIdRequired,
                    PlantValidationCodes.PlantingDateRequired,
                    RegisterPlantsValidationCodes.PlantingDateInFuture,
                    RegisterPlantsValidationCodes.InitialStatusInvalidValue,
                    RegisterPlantsValidationCodes.StatusEffectiveDateRequired,
                    RegisterPlantsValidationCodes.StatusEffectiveDateMismatchWithPlantingDate,
                    RegisterPlantsValidationCodes.StatusEffectiveDateBeforePlantingDate,
                    RegisterPlantsValidationCodes.StatusEffectiveDateInFuture,
                    RegisterPlantsValidationCodes.StatusReasonRequired,
                    RegisterPlantsValidationCodes.StatusReasonNotAllowed,
                    PlantValidationCodes.ReasonTooLong,
                    RegisterPlantsValidationCodes.NotesTooLong,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid,
                    RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed,
                    RegisterPlantsValidationCodes.ConfirmationNotAllowedForEmptyMode);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    PlantErrors.BatchSizeExceededCode,
                    PlantErrors.RowHasNoPositionsCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantPositionErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyErrors.Inactive.Code,
                    PlantErrors.PositionRequiresReplacementCode,
                    PlantErrors.AllPositionsOccupiedCode,
                    PlantErrors.OccupiedPositionsConfirmationRequiredCode,
                    PlantErrors.StaleConfirmationSnapshotCode,
                    PlantErrors.ActivePlantAlreadyExistsAtPositionCode);
            });

        // VarietyLifecycles_Create (UC-045)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.CreateAsync),
            expectedOperationId: "VarietyLifecycles_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-unique-constraint");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.VarietyIdRequired,
                    VarietyLifecycleValidationCodes.EffectiveDateRequired,
                    VarietyLifecycleValidationCodes.ProtocolCodeRequired,
                    VarietyLifecycleValidationCodes.ProtocolCodeTooLong,
                    VarietyLifecycleValidationCodes.ProtocolNameRequired,
                    VarietyLifecycleValidationCodes.ProtocolNameTooLong,
                    VarietyLifecycleValidationCodes.StandardCodeRequired,
                    VarietyLifecycleValidationCodes.StandardCodeTooLong,
                    VarietyLifecycleValidationCodes.StandardVersionRequired,
                    VarietyLifecycleValidationCodes.StandardVersionTooLong,
                    VarietyLifecycleValidationCodes.TechnicalReferenceTooLong,
                    VarietyLifecycleValidationCodes.ScopeTypeInvalid,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsRequired,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefRequired,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong,
                    VarietyLifecycleValidationCodes.ChangeSummaryTooLong,
                    VarietyLifecycleValidationCodes.StagesRequired,
                    VarietyLifecycleValidationCodes.StagesElementRequired,
                    VarietyLifecycleValidationCodes.StageOrderInvalid,
                    VarietyLifecycleValidationCodes.StageOrderDuplicate,
                    VarietyLifecycleValidationCodes.StageNameRequired,
                    VarietyLifecycleValidationCodes.StageNameTooLong,
                    VarietyLifecycleValidationCodes.StageDescriptionTooLong,
                    VarietyLifecycleValidationCodes.VietGapClauseRefTooLong,
                    VarietyLifecycleValidationCodes.SeasonalStagesNotNull,
                    VarietyLifecycleValidationCodes.SeasonalStagesRequired,
                    VarietyLifecycleValidationCodes.SeasonalStagesElementRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate,
                    VarietyLifecycleValidationCodes.SeasonalStageNameRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageNameTooLong,
                    VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid,
                    VarietyLifecycleValidationCodes.TransitionCriteriaTooLong,
                    VarietyLifecycleValidationCodes.CareActionsNotNull,
                    VarietyLifecycleValidationCodes.CareActionsElementRequired,
                    VarietyLifecycleValidationCodes.CareTypeRequired,
                    VarietyLifecycleValidationCodes.CareTypeTooLong,
                    VarietyLifecycleValidationCodes.RecurrenceInvalid,
                    VarietyLifecycleValidationCodes.RecurringRuleInvalid,
                    VarietyLifecycleValidationCodes.OneTimeRuleInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision,
                    VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid,
                    VarietyLifecycleValidationCodes.EnforcementLevelInvalid,
                    VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid,
                    VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong,
                    VarietyLifecycleValidationCodes.RecommendedDosageTooLong,
                    VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.ProhibitedInputProductCode,
                    VarietyLifecycleErrors.ApproverCredentialsRequiredCode,
                    VarietyLifecycleErrors.DesignatedOrchardsRequiredCode,
                    VarietyLifecycleErrors.InvalidExpectedDurationDaysCode,
                    VarietyLifecycleErrors.InvalidToleranceDaysCode,
                    VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    VarietyErrors.NotFoundCode,
                    InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        // VarietyLifecycles_Update (UC-046)
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.UpdateAsync),
            expectedOperationId: "VarietyLifecycles_Update",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.EffectiveDateRequired,
                    VarietyLifecycleValidationCodes.RowVersionRequired,
                    VarietyLifecycleValidationCodes.RowVersionInvalid,
                    VarietyLifecycleValidationCodes.ReasonTooLong,
                    VarietyLifecycleValidationCodes.ProtocolNameRequired,
                    VarietyLifecycleValidationCodes.ProtocolNameTooLong,
                    VarietyLifecycleValidationCodes.StandardCodeRequired,
                    VarietyLifecycleValidationCodes.StandardCodeTooLong,
                    VarietyLifecycleValidationCodes.StandardVersionRequired,
                    VarietyLifecycleValidationCodes.StandardVersionTooLong,
                    VarietyLifecycleValidationCodes.TechnicalReferenceTooLong,
                    VarietyLifecycleValidationCodes.ScopeTypeInvalid,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsRequired,
                    VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired,
                    VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefRequired,
                    VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong,
                    VarietyLifecycleValidationCodes.ChangeSummaryTooLong,
                    VarietyLifecycleValidationCodes.StagesRequired,
                    VarietyLifecycleValidationCodes.StagesElementRequired,
                    VarietyLifecycleValidationCodes.StageOrderInvalid,
                    VarietyLifecycleValidationCodes.StageOrderDuplicate,
                    VarietyLifecycleValidationCodes.StageNameRequired,
                    VarietyLifecycleValidationCodes.StageNameTooLong,
                    VarietyLifecycleValidationCodes.StageDescriptionTooLong,
                    VarietyLifecycleValidationCodes.VietGapClauseRefTooLong,
                    VarietyLifecycleValidationCodes.SeasonalStagesNotNull,
                    VarietyLifecycleValidationCodes.SeasonalStagesRequired,
                    VarietyLifecycleValidationCodes.SeasonalStagesElementRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid,
                    VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate,
                    VarietyLifecycleValidationCodes.SeasonalStageNameRequired,
                    VarietyLifecycleValidationCodes.SeasonalStageNameTooLong,
                    VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid,
                    VarietyLifecycleValidationCodes.TransitionCriteriaTooLong,
                    VarietyLifecycleValidationCodes.CareActionsNotNull,
                    VarietyLifecycleValidationCodes.CareActionsElementRequired,
                    VarietyLifecycleValidationCodes.CareTypeRequired,
                    VarietyLifecycleValidationCodes.CareTypeTooLong,
                    VarietyLifecycleValidationCodes.RecurrenceInvalid,
                    VarietyLifecycleValidationCodes.RecurringRuleInvalid,
                    VarietyLifecycleValidationCodes.OneTimeRuleInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityInvalid,
                    VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision,
                    VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid,
                    VarietyLifecycleValidationCodes.EnforcementLevelInvalid,
                    VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid,
                    VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong,
                    VarietyLifecycleValidationCodes.RecommendedDosageTooLong,
                    VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode,
                    VarietyLifecycleErrors.ProhibitedInputProductCode,
                    VarietyLifecycleErrors.ApproverCredentialsRequiredCode,
                    VarietyLifecycleErrors.ChangeSummaryRequiredCode,
                    VarietyLifecycleErrors.DesignatedOrchardsRequiredCode,
                    VarietyLifecycleErrors.InvalidExpectedDurationDaysCode,
                    VarietyLifecycleErrors.InvalidToleranceDaysCode,
                    VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    VarietyLifecycleErrors.NotFoundCode,
                    InputProductErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.OrchardInactive.Code,
                    VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code,
                    CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CommonErrors.ConcurrencyConflict.Code);
            });

        // VarietyLifecycles_GetById
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetByIdAsync),
            expectedOperationId: "VarietyLifecycles_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired,
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The cooperative variety lifecycle protocol was not found or is not accessible to the caller.");
            });

        // VarietyLifecycles_GetCurrentByVariety
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetCurrentByVarietyAsync),
            expectedOperationId: "VarietyLifecycles_GetCurrentByVariety",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.VarietyIdRequired,
                    VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The current cooperative variety lifecycle protocol was not found for the specified variety.");
            });

        // VarietyLifecycles_GetPaged
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetPagedAsync),
            expectedOperationId: "VarietyLifecycles_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // VarietyLifecycles_GetVersions
        ForAction<VarietyLifecyclesController>(
            nameof(VarietyLifecyclesController.GetVersionsAsync),
            expectedOperationId: "VarietyLifecycles_GetVersions",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    VarietyLifecycleValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    VarietyLifecycleErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The cooperative variety lifecycle protocol was not found or is not accessible to the caller.");
            });

        // InventoryItems_CreateLocalMaterial
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateLocalMaterialAsync),
            expectedOperationId: "InventoryItems_CreateLocalMaterial",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.ConversionFactorRequired,
                    InventoryItemValidationCodes.ConversionFactorPositive,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.ConversionFactorPrecisionInvalid,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit or the purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.StockUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        // InventoryItems_CreateLocalTool
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateLocalToolAsync),
            expectedOperationId: "InventoryItems_CreateLocalTool",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.StockUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        // CareTasks_GetPaged
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetPagedAsync),
            expectedOperationId: "CareTasks_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.MemberOrchardIdRequired,
                    CareTaskValidationCodes.PageNumberOutOfRange,
                    CareTaskValidationCodes.PageSizeOutOfRange,
                    CareTaskValidationCodes.StatusInvalidValue,
                    CareTaskValidationCodes.TaskTypeInvalidValue,
                    CareTaskValidationCodes.FromDateGreaterThanToDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // CareTasks_GetById
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetByIdAsync),
            expectedOperationId: "CareTasks_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
            });

        // CareTasks_CreateRoutine (UC-052)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CreateRoutineAsync),
            expectedOperationId: "CareTasks_CreateRoutine",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TargetScopeInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.CropSeasonIdRequired,
                    CareTaskValidationCodes.CropSeasonStageIdRequired,
                    CareTaskValidationCodes.TargetZoneIdRequired,
                    CareTaskValidationCodes.TargetRowIdRequired,
                    CareTaskValidationCodes.TargetPlantIdRequired,
                    CareTaskValidationCodes.SpecificPlantIdsRequired,
                    CareTaskValidationCodes.SpecificPlantIdsDuplicate,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.InvalidStructuralAdjustmentInterval.Code,
                    CareTaskErrors.AmbiguousCarePlanAdjustment.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    CropSeasonErrors.NotFoundCode,
                    CropSeasonErrors.StageNotFound.Code,
                    CropSeasonErrors.CareActionNotFound.Code,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.CropSeasonNotActive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Routine care task can only be created for an active crop season.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code,
                    CareTaskErrors.ExpectedCareTaskAlreadyExists.Code);
            });

        // CareTasks_Schedule
        ForAction<CareTasksController>(
            nameof(CareTasksController.ScheduleAsync),
            expectedOperationId: "CareTasks_Schedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TargetScopeInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.TargetZoneIdRequired,
                    CareTaskValidationCodes.TargetRowIdRequired,
                    CareTaskValidationCodes.TargetPlantIdRequired,
                    CareTaskValidationCodes.SpecificPlantIdsRequired,
                    CareTaskValidationCodes.SpecificPlantIdsDuplicate,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.PastExecutionDateNotAllowed.Code,
                    CareTaskErrors.InvalidResourceQuantity.Code,
                    CareTaskErrors.InvalidStructuralAdjustmentInterval.Code,
                    CareTaskErrors.AmbiguousCarePlanAdjustment.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The task cannot be scheduled in its current state, stage, or expected care occurrence.");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    CropSeasonErrors.PhiShorteningForbidden.Code, CropSeasonErrors.PhiEvidenceInsufficient.Code);
            });

        // CareTasks_UpdateDetails (UC-053)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UpdateDetailsAsync),
            expectedOperationId: "CareTasks_UpdateDetails",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.ExecutionMethodInvalid,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.DetailsLockedAfterStart.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Execution details cannot be modified after the care task has started.");
            });

        // CareTasks_UpdateNotes (UC-053 alt 1)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UpdateNotesAsync),
            expectedOperationId: "CareTasks_UpdateNotes",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
            });

        // CareTasks_Reschedule (UC-054)
        ForAction<CareTasksController>(
            nameof(CareTasksController.RescheduleAsync),
            expectedOperationId: "CareTasks_Reschedule",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.NewExecutionDateRequired,
                    CareTaskValidationCodes.ReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.PastExecutionDateNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Rescheduled execution date cannot be in the past.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
            });

        // CareTasks_Cancel (UC-055)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CancelAsync),
            expectedOperationId: "CareTasks_Cancel",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalid,
                    CareTaskValidationCodes.CancellationReasonRequired,
                    CareTaskValidationCodes.CancellationReasonTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.CancellationReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A cancellation reason is required when cancelling a care task.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested care task status transition is not valid from the current status.");
            });

        // CareTasks_GetPhoto (UC-057/058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.GetPhotoAsync),
            expectedOperationId: "CareTasks_GetPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TaskIdRequired,
                    CareTaskValidationCodes.PhotoIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task or completion photo was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage encountered an I/O fault or temporary outage while opening the photo stream.");
            });

        // CareTasks_Start (UC-057)
        ForAction<CareTasksController>(
            nameof(CareTasksController.StartAsync),
            expectedOperationId: "CareTasks_Start",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot transition to InProgress from its current status.");
            });

        // CareTasks_UploadPhoto (UC-057/058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.UploadPhotoAsync),
            expectedOperationId: "CareTasks_UploadPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.TaskIdRequired,
                    CareTaskValidationCodes.FileSourceRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code,
                    CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code,
                    CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code,
                    CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code,
                    CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code,
                    CareTaskErrors.PhotoAttachment.DecodeFailed.Code,
                    CareTaskErrors.PhotoAttachment.DecodeTimeout.Code,
                    CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.PhotoAttachment.UploadInProgress.Code,
                    CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code);
                mapping.AddOperationError(
                    StatusCodes.Status410Gone,
                    CareTaskErrors.PhotoAttachment.LeaseExpired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The upload reservation lease or idempotency window has expired.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    ApiErrorCodes.InvalidInput,
                    ErrorPayloadLocation.ErrorCode,
                    "The multipart upload request exceeds the 12 MiB maximum allowed envelope size.");
                mapping.AddOperationError(
                    StatusCodes.Status422UnprocessableEntity,
                    CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The replayed idempotency key payload SHA-256 hash does not match the committed upload.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    StorageErrors.DailyIngestionCeilingExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Admitting the upload would exceed the 2 GiB UTC daily storage ingestion ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    StorageErrors.LockFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Acquiring a distributed storage accounting lock failed unexpectedly.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    StorageErrors.IngressBusy.Code,
                    StorageErrors.DecoderBusy.Code,
                    StorageErrors.BlobUnavailable.Code,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    StorageErrors.LockTimeout.Code,
                    StorageErrors.LockCancelled.Code,
                    StorageErrors.DatabaseUnavailable.Code,
                    StorageErrors.CommitAmbiguous.Code);
                mapping.AddOperationError(
                    StatusCodes.Status507InsufficientStorage,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Logical storage volume capacity ceiling has been exceeded.");
            });

        // CareTasks_Complete (UC-057)
        ForAction<CareTasksController>(
            nameof(CareTasksController.CompleteAsync),
            expectedOperationId: "CareTasks_Complete",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.PhotoAttachmentIdsRequired,
                    CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit,
                    CareTaskValidationCodes.CompletionNotesMaxLength,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.CompletionReportRequired.Code,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot report completion from its current status.");
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage is temporarily unavailable while verifying photo existence.");
            });

        // CareTasks_Rework (UC-058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.ReworkAsync),
            expectedOperationId: "CareTasks_Rework",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.ReworkReasonRequired,
                    CareTaskValidationCodes.ReworkReasonMaxLength,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    CareTaskErrors.ReworkReasonRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A rework reason is required when requesting care task rework.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot be sent for rework from its current status.");
            });

        // CareTasks_Verify (UC-058)
        ForAction<CareTasksController>(
            nameof(CareTasksController.VerifyAsync),
            expectedOperationId: "CareTasks_Verify",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CareTaskValidationCodes.IdRequired,
                    CareTaskValidationCodes.RowVersionRequired,
                    CareTaskValidationCodes.RowVersionInvalidFormat,
                    CareTaskValidationCodes.ResourceVerificationsItemInvalid,
                    CareTaskValidationCodes.TotalLaborCostInvalid,
                    CareTaskValidationCodes.ActualVerifiedDateFutureDate);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.InvalidResourceQuantity.Code,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.DuplicateAssignment.Code,
                    CareTaskErrors.ToolQuantityMismatch.Code,
                    InventoryItemErrors.InsufficientSourcePool.Code);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    CareTaskErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task was not found or does not belong to the authenticated owner's orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    CareTaskErrors.InvalidStatusTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The care task cannot be verified from its current status.");
            });

        // Inspections_Create (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.CreateAsync),
            expectedOperationId: "Inspections_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    InspectionValidationCodes.DateRequired,
                    InspectionValidationCodes.ScopeRequired,
                    InspectionValidationCodes.ScopeInvalid,
                    InspectionValidationCodes.ResultRequired,
                    InspectionValidationCodes.ResultInvalid,
                    InspectionValidationCodes.TargetScopeInvalidTarget,
                    InspectionValidationCodes.TargetZoneIdInvalid,
                    InspectionValidationCodes.TargetRowIdInvalid,
                    InspectionValidationCodes.TargetPlantIdInvalid,
                    InspectionValidationCodes.PlannedCareActionIdInvalid,
                    InspectionValidationCodes.NotesTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InspectionResultErrors.FutureDateNotAllowed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Inspection date cannot be in the future relative to the current date in Vietnam timezone.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InspectionResultErrors.InvalidScope.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Inspection scope and target identifier are invalid or inconsistent.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    CareActionErrors.NotFoundCode);
            });

        // Inspections_GetPaged (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.GetPagedAsync),
            expectedOperationId: "Inspections_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.PageNumberInvalid,
                    CommonValidationCodes.PageSizeInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    InspectionValidationCodes.ScopeInvalid,
                    InspectionValidationCodes.ResultInvalid,
                    InspectionValidationCodes.DateRangeInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // Inspections_GetById (UC-063)
        ForAction<InspectionsController>(
            nameof(InspectionsController.GetByIdAsync),
            expectedOperationId: "Inspections_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.InspectionIdInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    InspectionResultErrors.NotFoundCode);
            });

        // Findings_Create (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.CreateAsync),
            expectedOperationId: "Findings_Create",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    FindingValidationCodes.RecordedDateRequired,
                    FindingValidationCodes.RecordedDateFutureDateNotAllowed,
                    FindingValidationCodes.ScopeRequired,
                    FindingValidationCodes.ScopeInvalid,
                    FindingValidationCodes.AffectedScopeInvalidTarget,
                    FindingValidationCodes.AffectedZoneIdInvalid,
                    FindingValidationCodes.AffectedRowIdInvalid,
                    FindingValidationCodes.AffectedPlantIdInvalid,
                    FindingValidationCodes.InspectionResultIdInvalid,
                    FindingValidationCodes.DescriptionRequired,
                    FindingValidationCodes.DescriptionTooLong,
                    FindingValidationCodes.NotesTooLong);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    FindingErrors.InvalidScope.Code,
                    FindingErrors.ObservationRequired.Code,
                    FindingErrors.CrossOrchardTarget.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    ZoneErrors.NotFoundCode,
                    PlantingRowErrors.NotFoundCode,
                    PlantErrors.NotFoundCode,
                    InspectionResultErrors.NotFoundCode);
            });

        // Findings_GetPaged (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.GetPagedAsync),
            expectedOperationId: "Findings_GetPaged",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.PageNumberInvalid,
                    CommonValidationCodes.PageSizeInvalid,
                    CommonValidationCodes.PageNumberOutOfRange,
                    FindingValidationCodes.StatusInvalid,
                    FindingValidationCodes.StatusFilterConflicting,
                    FindingValidationCodes.ScopeInvalid,
                    FindingValidationCodes.DateRangeInvalid);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        // Findings_GetById (UC-064)
        ForAction<FindingsController>(
            nameof(FindingsController.GetByIdAsync),
            expectedOperationId: "Findings_GetById",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
            });

        // Findings_AddObservation (UC-065)
        ForAction<FindingsController>(
            nameof(FindingsController.AddObservationAsync),
            expectedOperationId: "Findings_AddObservation",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    FindingValidationCodes.ObservationDateRequired,
                    FindingValidationCodes.ObservationDateFutureDateNotAllowed,
                    FindingValidationCodes.ObservationRequired,
                    FindingValidationCodes.ObservationTooLong,
                    FindingValidationCodes.RowVersionRequired,
                    FindingValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    FindingErrors.ObservationRequired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Observation text is required.");
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot be modified.");
            });

        // Findings_Resolve (UC-065)
        ForAction<FindingsController>(
            nameof(FindingsController.ResolveAsync),
            expectedOperationId: "Findings_Resolve",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    FindingValidationCodes.ResolvedDateRequired,
                    FindingValidationCodes.ResolvedDateFutureDateNotAllowed,
                    FindingValidationCodes.ObservationTooLong,
                    FindingValidationCodes.RowVersionRequired,
                    FindingValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot be modified.");
            });

        // Findings_CreateCorrectiveTask (UC-066)
        ForAction<FindingsController>(
            nameof(FindingsController.CreateCorrectiveTaskAsync),
            expectedOperationId: "Findings_CreateCorrectiveTask",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.OrchardIdInvalid,
                    CommonValidationCodes.FindingIdInvalid,
                    CareTaskValidationCodes.ExecutionDateRequired,
                    CareTaskValidationCodes.ExecutionDatePastDateNotAllowed,
                    CareTaskValidationCodes.TreatmentRequired,
                    CareTaskValidationCodes.TreatmentTooLong,
                    CareTaskValidationCodes.WorkInstructionsTooLong,
                    CareTaskValidationCodes.NotesTooLong,
                    CareTaskValidationCodes.FindingRowVersionRequired,
                    CareTaskValidationCodes.FindingRowVersionInvalidFormat,
                    CareTaskValidationCodes.PlannedResourcesDuplicateItem,
                    CareTaskValidationCodes.PlannedResourcesElementRequired,
                    CareTaskValidationCodes.PlannedResourcesItemIdRequired,
                    CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ErrorCode,
                    CareTaskErrors.TreatmentRequired.Code,
                    CareTaskErrors.CrossOrchardTarget.Code,
                    CareTaskErrors.InvalidPlannedQuantity.Code,
                    CareTaskErrors.InvalidResourceQuantity.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound, ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    FindingErrors.AlreadyResolved.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The abnormal finding is already resolved and cannot create a corrective care task.");
            });

        // Findings_UploadPhoto (UC-064 / Issue #68)
        ForAction<FindingsController>(
            nameof(FindingsController.UploadPhotoAsync),
            expectedOperationId: "Findings_UploadPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    FindingValidationCodes.OrchardIdRequired,
                    FindingValidationCodes.FindingIdRequired,
                    FindingValidationCodes.PhotoFileRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ErrorCode,
                    FindingErrors.TooManyPhotos.Code,
                    CareTaskErrors.PhotoAttachment.InvalidAttachment.Code,
                    CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code,
                    CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code,
                    CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code,
                    CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code,
                    CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code,
                    CareTaskErrors.PhotoAttachment.DecodeFailed.Code,
                    CareTaskErrors.PhotoAttachment.DecodeTimeout.Code,
                    CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode);
                mapping.AddOperationErrors(
                    StatusCodes.Status409Conflict,
                    ErrorPayloadLocation.ErrorCode,
                    FindingErrors.AlreadyResolved.Code,
                    CareTaskErrors.PhotoAttachment.UploadInProgress.Code,
                    CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code);
                mapping.AddOperationError(
                    StatusCodes.Status410Gone,
                    CareTaskErrors.PhotoAttachment.LeaseExpired.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The upload reservation lease or idempotency window has expired.");
                mapping.AddOperationError(
                    StatusCodes.Status413PayloadTooLarge,
                    ApiErrorCodes.InvalidInput,
                    ErrorPayloadLocation.ErrorCode,
                    "The multipart upload request exceeds the 12 MiB maximum allowed envelope size.");
                mapping.AddOperationError(
                    StatusCodes.Status422UnprocessableEntity,
                    CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The replayed idempotency key payload SHA-256 hash does not match the committed upload.");
                mapping.AddOperationError(
                    StatusCodes.Status429TooManyRequests,
                    StorageErrors.DailyIngestionCeilingExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Admitting the upload would exceed the 2 GiB UTC daily storage ingestion ceiling.");
                mapping.AddOperationError(
                    StatusCodes.Status500InternalServerError,
                    StorageErrors.LockFailed.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Acquiring a distributed storage accounting lock failed unexpectedly.");
                mapping.AddOperationErrors(
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorPayloadLocation.ErrorCode,
                    StorageErrors.IngressBusy.Code,
                    StorageErrors.DecoderBusy.Code,
                    StorageErrors.BlobUnavailable.Code,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    StorageErrors.LockTimeout.Code,
                    StorageErrors.LockCancelled.Code,
                    StorageErrors.DatabaseUnavailable.Code,
                    StorageErrors.CommitAmbiguous.Code);
                mapping.AddOperationError(
                    StatusCodes.Status507InsufficientStorage,
                    StorageErrors.CapacityUnknownOrExceeded.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Logical storage volume capacity ceiling has been exceeded.");
            });

        // Findings_GetPhoto (UC-064 / Issue #68)
        ForAction<FindingsController>(
            nameof(FindingsController.GetPhotoAsync),
            expectedOperationId: "Findings_GetPhoto",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    FindingValidationCodes.OrchardIdRequired,
                    FindingValidationCodes.FindingIdRequired,
                    FindingValidationCodes.PhotoIdRequired);
                mapping.AddOperationErrors(
                    StatusCodes.Status404NotFound,
                    ErrorPayloadLocation.ErrorCode,
                    MemberOrchardErrors.NotFoundCode,
                    FindingErrors.NotFoundCode,
                    FindingErrors.PhotoNotFoundCode);
                mapping.AddOperationError(
                    StatusCodes.Status503ServiceUnavailable,
                    StorageErrors.BlobUnavailable.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical blob storage encountered an I/O fault or temporary outage while opening the finding photo stream.");
            });
    }

    public void ForAction<TController>(
        string actionMethodName,
        string expectedOperationId,
        Action<OperationMappingDefinition> configure)
    {
        var def = new OperationMappingDefinition(typeof(TController), actionMethodName, expectedOperationId);
        configure(def);
        _mappings[(typeof(TController), actionMethodName)] = def;
    }

    public OperationMappingDefinition? FindMapping(Type controllerType, string actionMethodName)
    {
        if (_mappings.TryGetValue((controllerType, actionMethodName), out var mapping))
        {
            return mapping;
        }

        return null;
    }
}
