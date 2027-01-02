using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    // Reconfirmation, receipt and weighing, grade suggestions, offer responses and commitment adjustments of output coordination.
    private static Dictionary<string, ExpectedOperationSpec> CreateOfferResponsesOracle() => new()
    {
        ["DeliveryLots_Receive"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.ReceiveAsync),
            OperationId = "DeliveryLots_Receive", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode"), ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotDelivered", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_CorrectReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CorrectReceiptAsync),
            OperationId = "DeliveryLots_CorrectReceipt", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"), ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode"), ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotReceived", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_RespondToReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.RespondToReceiptAsync),
            OperationId = "DeliveryLots_RespondToReceipt", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.ReceiptDisputeReasonRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotReceived", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["GradeSuggestions_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(GradeSuggestionsController), ActionMethodName = nameof(GradeSuggestionsController.GetAsync),
            OperationId = "GradeSuggestions_Get", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("HarvestGrade.VarietyId.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("Variety.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_CloseRegistration"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.CloseRegistrationAsync),
            OperationId = "OfferResponses_CloseRegistration", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"), ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.RegistrationAlreadyClosed", "errorCode"), ("OrchardSupplyRequest.AlreadyClosed", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_GetOrchardAllocations"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.GetOrchardAllocationsAsync),
            OperationId = "OfferResponses_GetOrchardAllocations", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_RespondToAllocation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RespondToAllocationAsync),
            OperationId = "OfferResponses_RespondToAllocation", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem"), ("ContractAllocation.ResponsePeriodEnded", "errorCode"), ("ContractAllocation.DeclineReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("ContractAllocation.NotFound", "errorCode")],
                [409] = [("ContractAllocation.ResponseNotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_RespondToSupplementary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RespondToSupplementaryAsync),
            OperationId = "OfferResponses_RespondToSupplementary", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem"), ("ContractAllocation.ResponsePeriodEnded", "errorCode"), ("ContractAllocation.DeclineReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SupplementaryRequest.NotFound", "errorCode")],
                [409] = [("ContractAllocation.ResponseNotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_RequestAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RequestAdjustmentAsync),
            OperationId = "OfferResponses_RequestAdjustment", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("CommitmentAdjustment.Input.InvalidValue", "validationErrorItem"), ("CommitmentAdjustment.InvalidQuantity", "errorCode"), ("CommitmentAdjustment.BelowDelivered", "errorCode"), ("CommitmentAdjustment.TextRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("CommitmentAdjustment.NoAcceptedAllocation", "errorCode"), ("CommitmentAdjustment.PendingExists", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_GetAdjustments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.GetAdjustmentsAsync),
            OperationId = "OfferResponses_GetAdjustments", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_GetContractAllocations"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.GetContractAllocationsAsync),
            OperationId = "OfferResponses_GetContractAllocations", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_DecideAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.DecideAdjustmentAsync),
            OperationId = "OfferResponses_DecideAdjustment", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("CommitmentAdjustment.Input.InvalidValue", "validationErrorItem"), ("CommitmentAdjustment.BelowDelivered", "errorCode"), ("CommitmentAdjustment.TextRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CommitmentAdjustment.NotFound", "errorCode")],
                [409] = [("CommitmentAdjustment.NotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Reconfirm"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.ReconfirmAsync),
            OperationId = "Commitments_Reconfirm",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode"),
                    ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("OutputCommitment.AboveExpectedYield", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.NoReconfirmationNeeded", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
    };
}
