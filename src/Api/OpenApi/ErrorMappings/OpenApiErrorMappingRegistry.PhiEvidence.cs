using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.PhiEvidence.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterPhiEvidence()
    {
        ForAction<PhiEvidenceController>(nameof(PhiEvidenceController.GetListAsync), "PhiEvidence_GetList", mapping =>
        {
            ConfigurePhiEvidence(mapping, hasEvidenceId: false, hasBody: false);
            mapping.ApplyProfile("common-model-binding-query");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange, CommonValidationCodes.PageSizeOutOfRange);
        });

        ForAction<PhiEvidenceController>(nameof(PhiEvidenceController.GetByIdAsync), "PhiEvidence_GetById", mapping =>
        {
            ConfigurePhiEvidence(mapping, hasEvidenceId: true, hasBody: false);
        });

        ForAction<PhiEvidenceController>(nameof(PhiEvidenceController.SubmitAsync), "PhiEvidence_Submit", mapping =>
        {
            ConfigurePhiEvidence(mapping, hasEvidenceId: false, hasBody: true);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.Both, PhiEvidenceErrors.InvalidContent.Code);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, PhiEvidenceErrors.ApplicationAlreadyRecorded.Code);
            mapping.ApplyProfile("common-uow-unique-constraint");
        });

        ForAction<PhiEvidenceController>(nameof(PhiEvidenceController.CorrectAsync), "PhiEvidence_Correct", mapping =>
        {
            ConfigurePhiEvidence(mapping, hasEvidenceId: true, hasBody: true);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, PhiEvidenceValidationCodes.RowVersionInvalid);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.Both, PhiEvidenceErrors.InvalidContent.Code);
        });

        ForAction<PhiEvidenceController>(nameof(PhiEvidenceController.ReviewAsync), "PhiEvidence_Review", mapping =>
        {
            ConfigurePhiEvidence(mapping, hasEvidenceId: true, hasBody: true);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, PhiEvidenceValidationCodes.ReviewInvalid);
            mapping.AddOperationErrors(403, ErrorPayloadLocation.ErrorCode, PhiEvidenceErrors.SelfReviewForbidden.Code);
        });
    }

    private static void ConfigurePhiEvidence(OperationMappingDefinition mapping, bool hasEvidenceId, bool hasBody)
    {
        mapping.ApplyProfile("common-auth-challenge");
        mapping.ApplyProfile("common-authz-forbid");
        mapping.ApplyProfile("common-validation-behaviour");
        mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, CommonValidationCodes.CropSeasonIdInvalid);
        mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, CropSeasonErrors.NotFoundCode);

        if (hasEvidenceId)
        {
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, PhiEvidenceValidationCodes.IdRequired);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, PhiEvidenceErrors.NotFoundCode);
        }

        if (hasBody)
        {
            mapping.ApplyProfile("common-model-binding-body");
            mapping.ApplyProfile("common-content-negotiation");
            mapping.ApplyProfile("common-uow-concurrency");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, PhiEvidenceValidationCodes.ContentInvalid);
        }
    }
}
