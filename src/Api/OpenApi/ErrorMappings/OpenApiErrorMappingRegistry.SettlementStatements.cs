using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Settlements.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterSettlementStatements()
    {
        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.GetListAsync), "SettlementStatements_GetList", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.PrepareAsync), "SettlementStatements_Prepare", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, FulfillmentValidationCodes.ContractIdRequired);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NothingToSettleCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.ContractNotEndedCode,
                SettlementStatementErrors.LotsPendingCode,
                SettlementStatementErrors.ShipmentsMissingCode,
                SettlementStatementErrors.PriceMissingCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.UpdateDeductionsAsync), "SettlementStatements_UpdateDeductions", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SettlementValidationCodes.StatementInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.DeductionInvalidCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.InvalidStatusCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.IssueAsync), "SettlementStatements_Issue", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SettlementValidationCodes.StatementInvalidValue);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode,
                SettlementStatementErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.ContractNotEndedCode,
                SettlementStatementErrors.LotsPendingCode,
                SettlementStatementErrors.ShipmentsMissingCode,
                SettlementStatementErrors.InvalidStatusCode,
                SettlementStatementErrors.DraftOutdatedCode,
                SettlementStatementErrors.InputAlreadyDeductedCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.CancelAsync), "SettlementStatements_Cancel", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SettlementValidationCodes.StatementInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.ReasonRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.InvalidStatusCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.RecordPaymentAsync), "SettlementStatements_RecordPayment", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SettlementValidationCodes.PaymentInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.PaymentInvalidCode,
                AttachmentErrors.InvalidUploadPurposeCode,
                AttachmentErrors.UploadExpiredCode,
                AttachmentErrors.InvalidFileContentCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NotFoundCode,
                AttachmentErrors.UploadNotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NotConfirmedCode,
                SettlementStatementErrors.ReturnNotSettledCode,
                AttachmentErrors.UploadConflictCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.GetOrchardListAsync), "SettlementStatements_GetOrchardList", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired, CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode);
        });

        ForAction<SettlementStatementsController>(nameof(SettlementStatementsController.RespondAsync), "SettlementStatements_Respond", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SettlementValidationCodes.StatementInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.ReasonRequiredCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, SettlementStatementErrors.InvalidStatusCode,
                CommonErrors.ConcurrencyConflict.Code);
        });
    }
}
