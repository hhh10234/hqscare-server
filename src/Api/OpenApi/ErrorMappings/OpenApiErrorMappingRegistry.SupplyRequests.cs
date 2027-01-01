using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterSupplyRequests()
    {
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
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode,
                SupplyRequestItemErrors.DeliveryDeadlineExceedsContractCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code);
        });

        ForAction<SupplyRequestsController>(nameof(SupplyRequestsController.DeleteAsync), "SupplyRequests_Delete", mapping =>
        {
            mapping.ApplyProfile("common-model-binding-query");
            mapping.ApplyProfile("common-validation-behaviour");
            mapping.ApplyProfile("common-auth-challenge");
            mapping.ApplyProfile("common-authz-forbid");
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, SupplyRequestValidationCodes.IdRequired,
                SupplyRequestValidationCodes.RowVersionRequired, SupplyRequestValidationCodes.RowVersionInvalidValue);
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.InvalidStatusTransitionCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OrchardSupplyRequestErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, CommonErrors.ConcurrencyConflict.Code);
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
                OrchardSupplyRequestErrors.ResponseDeadlineExpiredCode, SupplyRequestItemErrors.MemberPurchasePriceRequiredCode,
                SupplyRequestItemErrors.DeliveryDeadlineExceedsContractCode);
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
                SupplyRequestItemErrors.DowngradedPriceInvalidCode, SupplyRequestItemErrors.ServiceFeeInvalidCode,
                SupplyRequestItemErrors.DeliveryDeadlineInPastCode, SupplyRequestItemErrors.DeliveryDeadlineExceedsContractCode);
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
            mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, SupplyRequestItemErrors.DeliveryDeadlineExceedsContractCode);
            mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, OutputContractErrors.NotFoundCode);
            mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, OutputContractErrors.ContractAlreadyCompletedCode, OutputContractErrors.ContractNotOpenCode,
                CommonErrors.ConcurrencyConflict.Code, OrchardSupplyRequestErrors.CodeAlreadyExistsCode);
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
    }
}
