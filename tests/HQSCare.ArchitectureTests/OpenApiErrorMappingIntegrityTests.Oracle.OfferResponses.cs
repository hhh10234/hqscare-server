using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    // Reconfirmation, receipt and weighing, and grade suggestions of output coordination.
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
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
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
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"), ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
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
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.NoReconfirmationNeeded", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
    };
}
