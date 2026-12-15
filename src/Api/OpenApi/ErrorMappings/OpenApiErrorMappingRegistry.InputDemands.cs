using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInputDemands()
    {
        ForAction<InputDemandsController>(nameof(InputDemandsController.GetMinePagedAsync), "InputDemands_GetMinePaged", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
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
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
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
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                InputCoordinationValidationCodes.InputCampaignCampaignIdRequired,
                InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired,
                InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired);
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
    }
}
