using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOutputContracts()
    {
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
                OutputContractValidationCodes.NotesTooLong, OutputContractValidationCodes.PenaltyTermsTooLong, OutputContractValidationCodes.ItemsRequiredField,
                OutputContractValidationCodes.ItemsInvalidValue, OutputContractValidationCodes.DeliveryDeadlineInPast,
                OutputContractValidationCodes.SigningDateInFuture, OutputContractValidationCodes.DeliveryDeadlineExceedsExpiry, OutputContractValidationCodes.ItemsUnitNotMass,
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
                OutputContractValidationCodes.HandoverDateInFuture, OutputContractValidationCodes.HandoverDateBeforeSigning, OutputContractValidationCodes.FinalUploadIdsRequired,
                OutputContractValidationCodes.FinalUploadIdsInvalidValue, OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractCompletionConditionsNotMetCode,
                OutputContractErrors.FinalHandoverDocumentRequiredCode,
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
                OutputContractValidationCodes.HandoverDateRequired, OutputContractValidationCodes.HandoverDateInFuture, OutputContractValidationCodes.HandoverDateBeforeSigning,
                OutputContractValidationCodes.FinalUploadIdsInvalidValue, OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.DeliveryLotAwaitingInspectionCode,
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
                OutputContractValidationCodes.NotesTooLong, OutputContractValidationCodes.PenaltyTermsTooLong, OutputContractValidationCodes.ItemsRequiredField,
                OutputContractValidationCodes.ItemsInvalidValue, OutputContractValidationCodes.DeliveryDeadlineInPast,
                OutputContractValidationCodes.SigningDateInFuture, OutputContractValidationCodes.DeliveryDeadlineExceedsExpiry, OutputContractValidationCodes.ItemsUnitNotMass,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NoChangesCode, ContractItemErrors.RequiredBelowAcceptedCode,
                AttachmentErrors.InvalidUploadPurposeCode, AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, ContractItemErrors.NotFoundCode,
                FruitTypeErrors.NotFoundCode, UnitErrors.NotFoundCode, VarietyErrors.NotFoundCode, AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                ContractItemErrors.InUseCode, CommonErrors.ConcurrencyConflict.Code, AttachmentErrors.UploadConflictCode);
        });

        ForAction<OutputContractsController>(nameof(OutputContractsController.GetListAsync), "OutputContracts_GetList", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, OutputContractValidationCodes.SearchTermTooLong,
                OutputContractValidationCodes.StatusInvalidValue, OutputContractValidationCodes.SignedToBeforeSignedFrom,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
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

        ForAction<OutputContractsController>(nameof(OutputContractsController.RemoveAttachmentAsync), "OutputContracts_RemoveAttachment", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired,
                FulfillmentValidationCodes.AttachmentIdRequired, OutputContractValidationCodes.ReasonRequired, OutputContractValidationCodes.ReasonTooLong,
                OutputContractValidationCodes.UploadRowVersionsInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, AttachmentErrors.RemovalNotAllowedCode, AttachmentErrors.InvalidUploadPurposeCode,
                AttachmentErrors.UploadExpiredCode, AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode, AttachmentErrors.NotFoundCode,
                AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, AttachmentErrors.AlreadyRemovedCode, AttachmentErrors.UploadConflictCode,
                OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode, CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<OutputContractsController>(nameof(OutputContractsController.SetDeliveryScheduleAsync), "OutputContracts_SetDeliverySchedule", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired, OutputContractValidationCodes.ScheduleInvalidValue, OutputContractValidationCodes.RowVersionRequired);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, ContractItemErrors.ScheduleQuantityMismatchCode,
                ContractItemErrors.ScheduleDeadlineInvalidCode, ContractItemErrors.ScheduleDeadlineInPastCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode,
                ContractItemErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, ContractItemErrors.TrancheLockedCode,
                OutputContractErrors.ContractAlreadyCompletedCode,
                OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code);
        });
    }
}
