using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Commitments.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCommitments()
    {
        ForAction<CommitmentsController>(nameof(CommitmentsController.ReviseAsync), "Commitments_Revise", mapping =>
        {
            mapping.ApplyProfile("common-content-negotiation"); mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-validation-behaviour"); mapping.ApplyProfile("common-auth-challenge"); mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, MemberOrchardValidationCodes.OrchardIdRequired,
                CommitmentValidationCodes.IdRequired, CommitmentValidationCodes.RowVersionRequired, CommitmentValidationCodes.UpdateInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AlreadyWithdrawnCode, OutputCommitmentErrors.ResponseDeadlineExpiredCode,
                OutputCommitmentErrors.SupplyRequestClosedCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode, OutputCommitmentErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AboveExpectedYieldCode, CommonErrors.ConcurrencyConflict.Code, OutputContractErrors.ContractAlreadyCompletedCode,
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
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AboveExpectedYieldCode, CommonErrors.ConcurrencyConflict.Code, OutputContractErrors.ContractAlreadyCompletedCode,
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
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputCommitmentErrors.AboveExpectedYieldCode, OutputCommitmentErrors.AlreadyCommittedCode,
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
    }
}
