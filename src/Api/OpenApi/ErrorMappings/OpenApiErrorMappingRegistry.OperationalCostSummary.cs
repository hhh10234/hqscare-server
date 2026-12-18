using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.OperationalCostSummaries.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterOperationalCostSummary()
    {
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
    }
}
