using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    // AMENDMENT-v0.9: shipments, returns, member settlement, supply capacity, delivery schedule and expected yield.
    private static Dictionary<string, ExpectedOperationSpec> CreateShipmentAndSettlementOracle() => new()
    {
        ["BuyerShipments_GetProposal"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(BuyerShipmentsController), ActionMethodName = nameof(BuyerShipmentsController.GetProposalAsync),
            OperationId = "BuyerShipments_GetProposal", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["BuyerShipments_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(BuyerShipmentsController), ActionMethodName = nameof(BuyerShipmentsController.GetListAsync),
            OperationId = "BuyerShipments_GetList", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["BuyerShipments_Record"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(BuyerShipmentsController), ActionMethodName = nameof(BuyerShipmentsController.RecordAsync),
            OperationId = "BuyerShipments_Record", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("BuyerShipment.Shipment.InvalidValue", "validationErrorItem"), ("BuyerShipment.LinesInvalid", "errorCode"), ("BuyerShipment.ExceedsUnshipped", "errorCode"), ("BuyerShipment.DateInvalid", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("BuyerShipment.CodeAlreadyExists", "errorCode"), ("BuyerShipment.AboveTolerance", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Attachment.UploadConflict", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["BuyerShipments_RecordReturn"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(BuyerShipmentsController), ActionMethodName = nameof(BuyerShipmentsController.RecordReturnAsync),
            OperationId = "BuyerShipments_RecordReturn", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("BuyerShipment.Return.InvalidValue", "validationErrorItem"), ("BuyerShipment.ReturnPeriodEnded", "errorCode"), ("BuyerShipment.DateInvalid", "errorCode"), ("BuyerShipment.LinesInvalid", "errorCode"), ("BuyerShipment.ReturnExceedsShipped", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("BuyerShipment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
    };
}
