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
        ["SettlementStatements_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.GetListAsync),
            OperationId = "SettlementStatements_GetList", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["SettlementStatements_Prepare"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.PrepareAsync),
            OperationId = "SettlementStatements_Prepare", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("SettlementStatement.NothingToSettle", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("SettlementStatement.ContractNotEnded", "errorCode"), ("SettlementStatement.LotsPending", "errorCode"), ("SettlementStatement.ShipmentsMissing", "errorCode"), ("SettlementStatement.PriceMissing", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")]
            }
        },
        ["SettlementStatements_UpdateDeductions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.UpdateDeductionsAsync),
            OperationId = "SettlementStatements_UpdateDeductions", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SettlementStatement.Input.InvalidValue", "validationErrorItem"), ("SettlementStatement.DeductionInvalid", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SettlementStatement.NotFound", "errorCode")],
                [409] = [("SettlementStatement.InvalidStatus", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SettlementStatements_Issue"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.IssueAsync),
            OperationId = "SettlementStatements_Issue", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SettlementStatement.Input.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("SettlementStatement.NotFound", "errorCode")],
                [409] = [("SettlementStatement.ContractNotEnded", "errorCode"), ("SettlementStatement.LotsPending", "errorCode"), ("SettlementStatement.ShipmentsMissing", "errorCode"), ("SettlementStatement.InvalidStatus", "errorCode"), ("SettlementStatement.DraftOutdated", "errorCode"), ("SettlementStatement.InputAlreadyDeducted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SettlementStatements_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.CancelAsync),
            OperationId = "SettlementStatements_Cancel", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SettlementStatement.Input.InvalidValue", "validationErrorItem"), ("SettlementStatement.ReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SettlementStatement.NotFound", "errorCode")],
                [409] = [("SettlementStatement.InvalidStatus", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SettlementStatements_RecordPayment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.RecordPaymentAsync),
            OperationId = "SettlementStatements_RecordPayment", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SettlementStatement.Payment.InvalidValue", "validationErrorItem"), ("SettlementStatement.PaymentInvalid", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SettlementStatement.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("SettlementStatement.NotConfirmed", "errorCode"), ("SettlementStatement.ReturnNotSettled", "errorCode"), ("Attachment.UploadConflict", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SettlementStatements_GetOrchardList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.GetOrchardListAsync),
            OperationId = "SettlementStatements_GetOrchardList", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["SettlementStatements_Respond"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SettlementStatementsController), ActionMethodName = nameof(SettlementStatementsController.RespondAsync),
            OperationId = "SettlementStatements_Respond", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SettlementStatement.Input.InvalidValue", "validationErrorItem"), ("SettlementStatement.ReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SettlementStatement.NotFound", "errorCode")],
                [409] = [("SettlementStatement.InvalidStatus", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyCapacity_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyCapacityController), ActionMethodName = nameof(SupplyCapacityController.GetAsync),
            OperationId = "SupplyCapacity_Get", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SupplyCapacity.Filter.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["OutputContracts_SetDeliverySchedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.SetDeliveryScheduleAsync),
            OperationId = "OutputContracts_SetDeliverySchedule", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("OutputContract.DeliverySchedule.InvalidValue", "validationErrorItem"), ("OutputContract.RowVersion.Required", "validationErrorItem"), ("ContractItem.ScheduleQuantityMismatch", "errorCode"), ("ContractItem.ScheduleDeadlineInvalid", "errorCode"), ("ContractItem.ScheduleDeadlineInPast", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractItem.NotFound", "errorCode")],
                [409] = [("ContractItem.TrancheLocked", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["CropSeasons_GetYieldHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController), ActionMethodName = nameof(CropSeasonsController.GetYieldHistoryAsync),
            OperationId = "CropSeasons_GetYieldHistory", HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.Validation", "validationErrorItem"), ("CropSeason.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode")]
            }
        },
        ["CropSeasons_SetExpectedYield"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController), ActionMethodName = nameof(CropSeasonsController.SetExpectedYieldAsync),
            OperationId = "CropSeasons_SetExpectedYield", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("CropSeason.Id.Required", "validationErrorItem"), ("CropSeason.RowVersion.Required", "validationErrorItem"), ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"), ("CropSeason.ExpectedYieldInvalid", "errorCode"), ("CropSeason.SeasonNotActive", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        }
    };
}
