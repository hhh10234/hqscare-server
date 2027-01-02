using HQSCare.Application.Features.Operations.Validation;
using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterDeliveryLots()
    {
        ForAction<SeasonOperationsController>(nameof(SeasonOperationsController.ReadAsync), "SeasonOperations_Read", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, OperationValidationCodes.Invalid);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OperationErrors.Missing.Code);
        });

        ForAction<SeasonOperationsController>(nameof(SeasonOperationsController.RecordAsync), "SeasonOperations_Record", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, OperationValidationCodes.Invalid);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OperationErrors.Missing.Code);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OperationErrors.Conflict.Code, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<DeliveryHoldsController>(nameof(DeliveryHoldsController.GetAsync), "DeliveryHolds_Get", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryHoldValidationCodes.FieldRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryHoldErrors.NotFound.Code);
        });

        ForAction<DeliveryHoldsController>(nameof(DeliveryHoldsController.DecideAsync), "DeliveryHolds_Decide", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                DeliveryHoldValidationCodes.FieldRequired, DeliveryHoldValidationCodes.DecisionInvalid);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryHoldErrors.NotFound.Code);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode,
                DeliveryHoldErrors.Conflict.Code, CommonErrors.ConcurrencyConflict.Code);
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
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode, DeliveryHoldErrors.Active.Code);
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
                DeliveryLotValidationCodes.FieldRequired, DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.DeliveryDateInFuture);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.CropSeasonVarietyMismatchCode,
                DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuotaCode, DeliveryLotErrors.OrchardNotEligibleForDeliveryCode,
                DeliveryLotErrors.SupplementaryRequestMismatchCode, DeliveryLotErrors.AllocationExceededConfirmationRequiredCode,
                DeliveryLotErrors.HarvestUnitMismatchCode, DeliveryLotErrors.ExceedsHarvestRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode, DeliveryLotErrors.TermsReconfirmationRequiredCode,
                OfferResponseErrors.AllocationNotAcceptedCode, OfferResponseErrors.SupplementaryNotAcceptedCode, DeliveryHoldErrors.Active.Code,
                DeliveryLotErrors.CodeAlreadyExistsCode);
        });

        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.UpdateAsync), "DeliveryLots_Update", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired,
                DeliveryLotValidationCodes.FieldInvalidValue, DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong,
                DeliveryLotValidationCodes.DeliveryDateInFuture);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NoChangesCode,
                DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuotaCode, DeliveryLotErrors.AllocationExceededConfirmationRequiredCode,
                DeliveryLotErrors.ExceedsHarvestRemainingCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotEditableCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode, DeliveryLotErrors.TermsReconfirmationRequiredCode, DeliveryHoldErrors.Active.Code);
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
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotInspectedCode, DeliveryLotErrors.AcceptedBelowShippedCode, OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code,
                DeliveryLotErrors.PhiViolationCode, DeliveryLotErrors.PhiEvidenceInsufficientCode, DeliveryHoldErrors.Active.Code);
        });

        // AMENDMENT-v0.7 §A2: receipt, receipt correction and the owner's response.
        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.ReceiveAsync), "DeliveryLots_Receive", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired, DeliveryLotValidationCodes.FieldInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.ReceivedQuantityInvalidCode,
                DeliveryLotErrors.WeighingNoteRequiredCode, DeliveryLotErrors.ReceiptTextTooLongCode, DeliveryLotErrors.ExceedsHarvestRemainingCode);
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
                DeliveryLotErrors.WeighingNoteRequiredCode, DeliveryLotErrors.ReceiptTextTooLongCode, DeliveryLotErrors.ExceedsHarvestRemainingCode);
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

        ForAction<DeliveryLotsController>(nameof(DeliveryLotsController.GetByIdAsync), "DeliveryLots_GetById", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query"); mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, DeliveryLotValidationCodes.FieldRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, DeliveryLotErrors.NotFoundCode);
        });
    }
}
