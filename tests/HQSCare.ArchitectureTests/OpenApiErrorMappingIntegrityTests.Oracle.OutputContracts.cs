using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateOutputContractsOracle() => new()
    {
        ["ContractDocumentUploads_Upload"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractDocumentUploadsController),
            ActionMethodName = nameof(ContractDocumentUploadsController.UploadAsync),
            OperationId = "ContractDocumentUploads_Upload",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.InvalidFileContent", "errorCode"), ("Attachment.UnsupportedFileType", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [413] = [("Storage.PayloadTooLarge", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["ContractDocumentUploads_GetReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractDocumentUploadsController),
            ActionMethodName = nameof(ContractDocumentUploadsController.GetReceiptAsync),
            OperationId = "ContractDocumentUploads_GetReceipt",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.UploadNotFound", "errorCode")]
            }
        },

        ["SeasonOperations_Read"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SeasonOperationsController),
            ActionMethodName = nameof(SeasonOperationsController.ReadAsync),
            OperationId = "SeasonOperations_Read",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("SeasonOperation.Input.Invalid", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SeasonOperation.Missing", "errorCode")],
            }
        },

        ["SeasonOperations_Record"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SeasonOperationsController),
            ActionMethodName = nameof(SeasonOperationsController.RecordAsync),
            OperationId = "SeasonOperations_Record",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("SeasonOperation.Input.Invalid", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SeasonOperation.Missing", "errorCode")],
                [409] = [("SeasonOperation.Conflict", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryHolds_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryHoldsController),
            ActionMethodName = nameof(DeliveryHoldsController.GetAsync),
            OperationId = "DeliveryHolds_Get",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryHold.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryHold.NotFound", "errorCode")],
            }
        },

        ["DeliveryHolds_Decide"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryHoldsController),
            ActionMethodName = nameof(DeliveryHoldsController.DecideAsync),
            OperationId = "DeliveryHolds_Decide",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryHold.Field.Required", "validationErrorItem"), ("DeliveryHold.Decision.Invalid", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryHold.NotFound", "errorCode")],
                [409] = [("DeliveryHold.Conflict", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryLots_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.CreateAsync),
            OperationId = "DeliveryLots_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.DeliveryDate.InFuture", "validationErrorItem"),
                    ("DeliveryLot.CropSeasonVarietyMismatch", "errorCode"), ("DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota", "errorCode"),
                    ("DeliveryLot.OrchardNotEligibleForDelivery", "errorCode"), ("DeliveryLot.SupplementaryRequestMismatch", "errorCode"),
                    ("DeliveryLot.AllocationExceededConfirmationRequired", "errorCode"), ("DeliveryLot.HarvestUnitMismatch", "errorCode"),
                    ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode"), ("DeliveryLot.PhiEvidenceInsufficient", "errorCode"),
                    ("DeliveryLot.TermsReconfirmationRequired", "errorCode"), ("DeliveryLot.AllocationNotAccepted", "errorCode"), ("DeliveryLot.SupplementaryNotAccepted", "errorCode"), ("DeliveryHold.Active", "errorCode"), ("DeliveryLot.CodeAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryLots_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.GetByIdAsync),
            OperationId = "DeliveryLots_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryLot.NotFound", "errorCode")]
            }
        },

        ["DeliveryLots_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.GetPagedAsync),
            OperationId = "DeliveryLots_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["DeliveryLots_Inspect"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.InspectAsync),
            OperationId = "DeliveryLots_Inspect",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.InvalidStatusForInspection", "errorCode"),
                    ("DeliveryLot.QualityResultRequired", "errorCode"), ("DeliveryLot.MassConservationViolation", "errorCode"), ("DeliveryLot.RejectionReasonRequired", "errorCode"),
                    ("DeliveryLot.RejectionDispositionRequired", "errorCode"), ("DeliveryLot.DestructionReasonRequired", "errorCode"), ("DeliveryLot.DowngradedPriceMissing", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode"), ("DeliveryLot.PhiEvidenceInsufficient", "errorCode"), ("DeliveryHold.Active", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryLots_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.UpdateAsync),
            OperationId = "DeliveryLots_Update", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.DeliveryDate.InFuture", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota", "errorCode"),
                    ("DeliveryLot.AllocationExceededConfirmationRequired", "errorCode"), ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotEditable", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.TermsReconfirmationRequired", "errorCode"), ("DeliveryHold.Active", "errorCode"),
                    ("DeliveryLot.PhiEvidenceInsufficient", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryLots_CorrectInspection"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CorrectInspectionAsync),
            OperationId = "DeliveryLots_CorrectInspection", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.QualityResultRequired", "errorCode"),
                    ("DeliveryLot.MassConservationViolation", "errorCode"), ("DeliveryLot.RejectionReasonRequired", "errorCode"),
                    ("DeliveryLot.RejectionDispositionRequired", "errorCode"), ("DeliveryLot.DestructionReasonRequired", "errorCode"), ("DeliveryLot.DowngradedPriceMissing", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.AcceptedBelowShipped", "errorCode"), ("DeliveryLot.NotInspected", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode"),
                    ("DeliveryLot.PhiEvidenceInsufficient", "errorCode"), ("DeliveryHold.Active", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["DeliveryLots_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CancelAsync),
            OperationId = "DeliveryLots_Cancel", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotEditable", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Allocations_Apply"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController),
            ActionMethodName = nameof(AllocationsController.ApplyAsync),
            OperationId = "Allocations_Apply",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"),
                    ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem"), ("ContractAllocation.Apply.InvalidValue", "validationErrorItem"),
                    ("ContractAllocation.BelowDeliveredQuantity", "errorCode"), ("ContractAllocation.RegistrationOpen", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"),
                    ("ContractAllocation.SnapshotStale", "errorCode"), ("ContractAllocation.ConfirmationRequired", "errorCode"), ("MemberOrchard.NotAvailableForSupply", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Allocations_Preview"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController),
            ActionMethodName = nameof(AllocationsController.PreviewAsync),
            OperationId = "Allocations_Preview",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"), ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem"),
                    ("ContractAllocation.BelowDeliveredQuantity", "errorCode"), ("ContractAllocation.RegistrationOpen", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("MemberOrchard.NotAvailableForSupply", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["ContractCommitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController),
            ActionMethodName = nameof(ContractCommitmentsController.GetPagedAsync),
            OperationId = "ContractCommitments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["ContractCommitments_GetSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController),
            ActionMethodName = nameof(ContractCommitmentsController.GetSummaryAsync),
            OperationId = "ContractCommitments_GetSummary",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["Commitments_Revise"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.ReviseAsync),
            OperationId = "Commitments_Revise",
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
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Commitments_Withdraw"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.WithdrawAsync),
            OperationId = "Commitments_Withdraw",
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
                    ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Commitments_Submit"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.SubmitAsync),
            OperationId = "Commitments_Submit",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.Items.Required", "validationErrorItem"), ("OutputCommitment.Items.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.ResponseDeadlineExpired", "errorCode"), ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode"), ("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputCommitment.AboveExpectedYield", "errorCode"), ("OutputCommitment.AlreadyCommitted", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Commitments_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.GetByIdAsync),
            OperationId = "Commitments_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")]
            }
        },

        ["Commitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.GetPagedAsync),
            OperationId = "Commitments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.SupplyRequestItemId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },

        ["OutputContracts_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.CreateAsync),
            OperationId = "OutputContracts_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.ContractCode.Required", "validationErrorItem"), ("OutputContract.ContractCode.TooLong", "validationErrorItem"),
                    ("OutputContract.BuyerName.Required", "validationErrorItem"), ("OutputContract.BuyerName.TooLong", "validationErrorItem"),
                    ("OutputContract.SigningDate.Required", "validationErrorItem"), ("OutputContract.SigningDate.InFuture", "validationErrorItem"), ("OutputContract.DeliveryDeadline.ExceedsExpiry", "validationErrorItem"), ("OutputContract.Items.UnitNotMass", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.Required", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.PrecedesSigning", "validationErrorItem"), ("OutputContract.Items.Required", "validationErrorItem"),
                    ("OutputContract.Notes.TooLong", "validationErrorItem"), ("OutputContract.PenaltyTerms.TooLong", "validationErrorItem"), ("OutputContract.Items.RequiredField", "validationErrorItem"),
                    ("OutputContract.Items.InvalidValue", "validationErrorItem"), ("OutputContract.DeliveryDeadline.InPast", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("FruitType.NotFound", "errorCode"), ("Unit.NotFound", "errorCode"), ("Variety.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.CodeAlreadyExists", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["OutputContracts_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetByIdAsync),
            OperationId = "OutputContracts_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["OutputContracts_Complete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.CompleteAsync),
            OperationId = "OutputContracts_Complete",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.HandoverDate.Required", "validationErrorItem"),
                    ("OutputContract.HandoverDate.InFuture", "validationErrorItem"), ("OutputContract.HandoverDate.BeforeSigning", "validationErrorItem"), ("OutputContract.FinalUploadIds.Required", "validationErrorItem"),
                    ("OutputContract.FinalUploadIds.InvalidValue", "validationErrorItem"), ("OutputContract.PrimaryFinalUploadId.NotInFinalUploads", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"),
                    ("OutputContract.ContractCompletionConditionsNotMet", "errorCode"),
                    ("OutputContract.FinalHandoverDocumentRequired", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["OutputContracts_CloseShort"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CloseShortAsync),
            OperationId = "OutputContracts_CloseShort", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem"), ("OutputContract.HandoverDate.Required", "validationErrorItem"),
                    ("OutputContract.HandoverDate.InFuture", "validationErrorItem"), ("OutputContract.HandoverDate.BeforeSigning", "validationErrorItem"), ("OutputContract.FinalUploadIds.InvalidValue", "validationErrorItem"),
                    ("OutputContract.PrimaryFinalUploadId.NotInFinalUploads", "validationErrorItem"), ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"),
                    ("OutputContract.DeliveryLotAwaitingInspection", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["OutputContracts_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CancelAsync),
            OperationId = "OutputContracts_Cancel", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputContract.ContractHasDeliveryLots", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["OutputContracts_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.UpdateAsync),
            OperationId = "OutputContracts_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem"),
                    ("OutputContract.BuyerName.Required", "validationErrorItem"), ("OutputContract.BuyerName.TooLong", "validationErrorItem"),
                    ("OutputContract.SigningDate.Required", "validationErrorItem"), ("OutputContract.SigningDate.InFuture", "validationErrorItem"), ("OutputContract.DeliveryDeadline.ExceedsExpiry", "validationErrorItem"), ("OutputContract.Items.UnitNotMass", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.Required", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.PrecedesSigning", "validationErrorItem"), ("OutputContract.Items.Required", "validationErrorItem"),
                    ("OutputContract.Notes.TooLong", "validationErrorItem"), ("OutputContract.PenaltyTerms.TooLong", "validationErrorItem"), ("OutputContract.Items.RequiredField", "validationErrorItem"),
                    ("OutputContract.Items.InvalidValue", "validationErrorItem"), ("OutputContract.DeliveryDeadline.InPast", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"), ("OutputContract.NoChanges", "errorCode"),
                    ("ContractItem.RequiredBelowAccepted", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractItem.NotFound", "errorCode"), ("FruitType.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"), ("Variety.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("ContractItem.InUse", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["OutputContracts_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetListAsync),
            OperationId = "OutputContracts_GetList",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.SearchTerm.TooLong", "validationErrorItem"),
                    ("OutputContract.Status.InvalidValue", "validationErrorItem"), ("OutputContract.SignedTo.BeforeSignedFrom", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["OutputContracts_GetAmendments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAmendmentsAsync),
            OperationId = "OutputContracts_GetAmendments",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["OutputContracts_GetAttachments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAttachmentsAsync),
            OperationId = "OutputContracts_GetAttachments",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["OutputContracts_GetAttachmentContent"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAttachmentContentAsync),
            OperationId = "OutputContracts_GetAttachmentContent",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Attachment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.NotFound", "errorCode"), ("Attachment.ContentNotFound", "errorCode")]
            }
        },

        ["OutputContracts_RemoveAttachment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.RemoveAttachmentAsync),
            OperationId = "OutputContracts_RemoveAttachment",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Attachment.Id.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"), ("OutputContract.Reason.TooLong", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"), ("Attachment.RemovalNotAllowed", "errorCode"),
                    ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("Attachment.AlreadyRemoved", "errorCode"), ("Attachment.UploadConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"),
                    ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Fulfillment_GetContributions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FulfillmentController),
            ActionMethodName = nameof(FulfillmentController.GetContributionsAsync),
            OperationId = "Fulfillment_GetContributions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },

        ["Fulfillment_GetSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FulfillmentController),
            ActionMethodName = nameof(FulfillmentController.GetSummaryAsync),
            OperationId = "Fulfillment_GetSummary",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"),
                    ("ContractItem.Id.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
    };
}
