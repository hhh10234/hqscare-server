using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    // Reconfirmation of output commitments.
    private static Dictionary<string, ExpectedOperationSpec> CreateOfferResponsesOracle() => new()
    {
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
