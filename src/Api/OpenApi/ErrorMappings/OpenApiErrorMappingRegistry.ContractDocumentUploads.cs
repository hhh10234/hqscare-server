using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterContractDocumentUploads()
    {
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
    }
}
