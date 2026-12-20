using HQSCare.Api.Controllers;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterCoordinationDocuments()
    {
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
    }
}
