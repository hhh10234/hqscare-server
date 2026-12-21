using HQSCare.Api.Controllers;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateInputCoordinationOracle() => new()
    {
        ["InputCampaigns_DeleteDraft"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.DeleteDraftAsync),
            OperationId = "InputCampaigns_DeleteDraft",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputCampaigns_CloseRegistration"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.CloseRegistrationAsync),
            OperationId = "InputCampaigns_CloseRegistration",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem"),
                    ("InputCampaign.Reason.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputCampaigns_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.CancelAsync),
            OperationId = "InputCampaigns_Cancel",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem"),
                    ("InputCampaign.Reason.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InputCampaign.CancellationNotAllowed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputCampaigns_ExportDemandSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.ExportDemandSummaryAsync),
            OperationId = "InputCampaigns_ExportDemandSummary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("InputCampaign.CampaignId.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("InputCampaign.NotFound", "errorCode")],
            }
        },

        ["CoordinationDocuments_Upload"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.UploadAsync),
            OperationId = "CoordinationDocuments_Upload",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.Content.OutOfRange", "validationErrorItem"), ("CoordinationDocument.FileName.InvalidFormat", "validationErrorItem"), ("CoordinationDocument.InvalidFile", "errorCode"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        },

        ["CoordinationDocuments_Download"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.DownloadAsync),
            OperationId = "CoordinationDocuments_Download",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.Id.Required", "validationErrorItem"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
            }
        },

        ["CoordinationDocuments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.GetPagedAsync),
            OperationId = "CoordinationDocuments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
            }
        },

        ["InputCampaigns_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetPagedAsync),
            OperationId = "InputCampaigns_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputCampaigns_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetByIdAsync),
            OperationId = "InputCampaigns_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputCampaigns_GetItemsPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetItemsPagedAsync),
            OperationId = "InputCampaigns_GetItemsPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputDemands_GetMinePaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetMinePagedAsync),
            OperationId = "InputDemands_GetMinePaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
            }
        },

        ["InputDemands_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetPagedAsync),
            OperationId = "InputDemands_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputCampaigns_GetDemandSummaryPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetDemandSummaryPagedAsync),
            OperationId = "InputCampaigns_GetDemandSummaryPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputDemands_GetAllocationsPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetAllocationsPagedAsync),
            OperationId = "InputDemands_GetAllocationsPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["InputHandovers_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetPagedAsync),
            OperationId = "InputHandovers_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
            }
        },

        ["InputHandovers_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetByIdAsync),
            OperationId = "InputHandovers_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputHandover.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode")
                ],
            }
        },

        ["InputHandovers_GetLinesPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetLinesPagedAsync),
            OperationId = "InputHandovers_GetLinesPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputHandover.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode")
                ],
            }
        },

        ["InputCampaigns_UpdateDraft"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.UpdateDraftAsync),
            OperationId = "InputCampaigns_UpdateDraft",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignName.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignName.TooLong", "validationErrorItem"),
                    ("InputCampaign.DeliveryWindowNote.TooLong", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.Required", "validationErrorItem"),
                    ("InputCampaign.InputProductId.Required", "validationErrorItem"),
                    ("InputCampaign.Items.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Items.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Items.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Items.Required", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Notes.TooLong", "validationErrorItem"),
                    ("InputCampaign.OfferedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.RegistrationDeadline.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SupplierArrangement.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierArrangement.TooLong", "validationErrorItem"),
                    ("InputCampaign.UnitId.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.InvalidRegistrationPeriod", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("ProductUnit.InvalidConfiguration", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["InputCampaigns_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.CreateAsync),
            OperationId = "InputCampaigns_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.CampaignName.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignName.TooLong", "validationErrorItem"),
                    ("InputCampaign.DeliveryWindowNote.TooLong", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.Required", "validationErrorItem"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.InputProductId.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Items.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Items.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Items.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Items.Required", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Notes.TooLong", "validationErrorItem"),
                    ("InputCampaign.OfferedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.RegistrationDeadline.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.InvalidRegistrationPeriod", "errorCode"),
                    ("InputCampaign.SupplierArrangement.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierArrangement.TooLong", "validationErrorItem"),
                    ("InputCampaign.UnitId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputCampaigns_Publish"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.PublishAsync),
            OperationId = "InputCampaigns_Publish",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CannotPublishWithoutItemsOrValidDeadline", "errorCode"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputDemands_Register"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.RegisterAsync),
            OperationId = "InputDemands_Register",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.CampaignItemId.Required", "validationErrorItem"),
                    ("InputDemand.DemandAlreadySubmitted", "errorCode"),
                    ("InputDemand.QuantityMustBePositive", "errorCode"),
                    ("InputDemand.RequestExceedsOfferedQuantity", "errorCode"),
                    ("InputDemand.RequestedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.RequestedQuantity.Required", "validationErrorItem"),
                    ("InputDemand.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CampaignItem.NotFound", "errorCode"),
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputDemands_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.UpdateAsync),
            OperationId = "InputDemands_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputDemand.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputDemand.Id.Required", "validationErrorItem"),
                    ("InputDemand.QuantityMustBePositive", "errorCode"),
                    ("InputDemand.Reason.Required", "validationErrorItem"),
                    ("InputDemand.Reason.TooLong", "validationErrorItem"),
                    ("InputDemand.RequestExceedsOfferedQuantity", "errorCode"),
                    ("InputDemand.RequestedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.RequestedQuantity.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("InputDemand.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputDemands_Withdraw"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.WithdrawAsync),
            OperationId = "InputDemands_Withdraw",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputDemand.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputDemand.Id.Required", "validationErrorItem"),
                    ("InputDemand.Reason.Required", "validationErrorItem"),
                    ("InputDemand.Reason.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("InputDemand.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputCampaigns_ConfirmPurchase"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.ConfirmPurchaseAsync),
            OperationId = "InputCampaigns_ConfirmPurchase",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("CampaignItem.AllocationExceedsPurchasedQuantity", "errorCode"),
                    ("CampaignItem.ContextResolutionFailed", "errorCode"),
                    ("CampaignItem.PurchasedQuantityAndPriceRequired", "errorCode"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ContextResolutionFailed", "errorCode"),
                    ("InputCampaign.ExpectedDeliveryDate.Required", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Items.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Items.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Items.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Items.Required", "validationErrorItem"),
                    ("InputCampaign.PurchasedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PurchasedQuantity.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierReference.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierReference.TooLong", "validationErrorItem"),
                    ("InputCampaign.UnitPrice.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.UnitPrice.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputDemands_SetAllocations"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.SetAllocationsAsync),
            OperationId = "InputDemands_SetAllocations",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("CampaignItem.AllocationExceedsPurchasedQuantity", "errorCode"),
                    ("CampaignItem.ContextResolutionFailed", "errorCode"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Allocations.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Allocations.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Allocations.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Allocations.Required", "validationErrorItem"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Reason.Required", "validationErrorItem"),
                    ("InputCampaign.Reason.TooLong", "validationErrorItem"),
                    ("InputDemand.AllocatedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.AllocatedQuantity.Required", "validationErrorItem"),
                    ("InputDemand.AllocationBelowHandedOverQuantity", "errorCode"),
                    ("InputDemand.DemandId.Required", "validationErrorItem"),
                    ("InputDemand.NegativeAllocatedQuantity", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputHandovers_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.CreateAsync),
            OperationId = "InputHandovers_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverDate.Required", "validationErrorItem"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputHandover.CampaignItemId.Required", "validationErrorItem"),
                    ("InputHandover.HandoverCode.Required", "validationErrorItem"),
                    ("InputHandover.HandoverCode.TooLong", "validationErrorItem"),
                    ("InputHandover.HandoverExceedsAllocation", "errorCode"),
                    ("InputHandover.HandoverExceedsAvailableStock", "errorCode"),
                    ("InputHandover.HandoverQuantity.OutOfRange", "validationErrorItem"),
                    ("InputHandover.HandoverQuantity.Required", "validationErrorItem"),
                    ("InputHandover.InvalidHandoverStatus", "errorCode"),
                    ("InputHandover.Lines.Duplicate", "validationErrorItem"),
                    ("InputHandover.Lines.InvalidValue", "validationErrorItem"),
                    ("InputHandover.Lines.OutOfRange", "validationErrorItem"),
                    ("InputHandover.Lines.Required", "validationErrorItem"),
                    ("InputHandover.Notes.TooLong", "validationErrorItem"),
                    ("InputHandover.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputHandovers_Confirm"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.ConfirmAsync),
            OperationId = "InputHandovers_Confirm",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputHandover.DiscrepancyReason.TooLong", "validationErrorItem"),
                    ("InputHandover.DiscrepancyReasonRequired", "errorCode"),
                    ("InputHandover.ExpectedInventoryVersion.InvalidFormat", "validationErrorItem"),
                    ("InputHandover.ExpectedInventoryVersion.Required", "validationErrorItem"),
                    ("InputHandover.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputHandover.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputHandover.HandoverLineId.Required", "validationErrorItem"),
                    ("InputHandover.Id.Required", "validationErrorItem"),
                    ("InputHandover.IncompatibleInventoryItem", "errorCode"),
                    ("InputHandover.InvalidHandoverStatus", "errorCode"),
                    ("InputHandover.InventoryItemId.Required", "validationErrorItem"),
                    ("InputHandover.Lines.Duplicate", "validationErrorItem"),
                    ("InputHandover.Lines.InvalidValue", "validationErrorItem"),
                    ("InputHandover.Lines.OutOfRange", "validationErrorItem"),
                    ("InputHandover.Lines.Required", "validationErrorItem"),
                    ("InputHandover.ReceiptOutOfRange", "errorCode"),
                    ("InputHandover.ReceivedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputHandover.ReceivedQuantity.Required", "validationErrorItem"),
                    ("InputHandover.ReceivedQuantityRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputHandover.AlreadyConfirmed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InputProducts_GetCategories"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.GetCategoriesAsync),
            OperationId = "InputProducts_GetCategories",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["InputProducts_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.GetPagedAsync),
            OperationId = "InputProducts_GetPaged",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["InputProducts_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.GetByIdAsync),
            OperationId = "InputProducts_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ]
            }
        },

        ["InputProducts_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.CreateAsync),
            OperationId = "InputProducts_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("InputProduct.UnitLinks.NullItem", "validationErrorItem"),
                    ("InputProduct.UnitLinks.Duplicate", "validationErrorItem"),
                    ("InputProduct.UnitId.Required", "validationErrorItem"),
                    ("InputProduct.IsStockUnit.Required", "validationErrorItem"),
                    ("InputProduct.IsPurchaseUnit.Required", "validationErrorItem"),
                    ("InputProduct.IsDefaultPurchase.Required", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.ProductName.Required", "validationErrorItem"),
                    ("InputProduct.ProductName.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.Required", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.Required", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InputProduct.Brand.TooLong", "validationErrorItem"),
                    ("InputProduct.Manufacturer.TooLong", "validationErrorItem"),
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem"),
                    (InputProductValidationCodes.RegistrationCodeTooLong, "validationErrorItem"),
                    (InputProductValidationCodes.VietGapPermittedStatusInvalidValue, "validationErrorItem"),
                    (InputProductValidationCodes.PreHarvestIntervalDaysNegative, "validationErrorItem"),
                    (InputProductValidationCodes.ReEntryIntervalHoursNegative, "validationErrorItem"),
                    (InputProductValidationCodes.UsageRestrictionNoteTooLong, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("ProductUnit.Inactive", "errorCode"),
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputProduct.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InputProducts_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.UpdateAsync),
            OperationId = "InputProducts_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("InputProduct.UnitLinks.NullItem", "validationErrorItem"),
                    ("InputProduct.UnitLinks.Duplicate", "validationErrorItem"),
                    ("InputProduct.UnitId.Required", "validationErrorItem"),
                    ("InputProduct.IsStockUnit.Required", "validationErrorItem"),
                    ("InputProduct.IsPurchaseUnit.Required", "validationErrorItem"),
                    ("InputProduct.IsDefaultPurchase.Required", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InputProduct.ProductName.Required", "validationErrorItem"),
                    ("InputProduct.ProductName.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.Required", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.Required", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InputProduct.Brand.TooLong", "validationErrorItem"),
                    ("InputProduct.Manufacturer.TooLong", "validationErrorItem"),
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem"),
                    (InputProductValidationCodes.RegistrationCodeTooLong, "validationErrorItem"),
                    (InputProductValidationCodes.VietGapPermittedStatusInvalidValue, "validationErrorItem"),
                    (InputProductValidationCodes.PreHarvestIntervalDaysNegative, "validationErrorItem"),
                    (InputProductValidationCodes.ReEntryIntervalHoursNegative, "validationErrorItem"),
                    (InputProductValidationCodes.UsageRestrictionNoteTooLong, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("ProductUnit.Inactive", "errorCode"),
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputProduct.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InputProducts_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.UpdateStatusAsync),
            OperationId = "InputProducts_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.IsActive.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InputProduct.AlreadyActive", "errorCode"),
                    ("InputProduct.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InputProducts_Delete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.DeleteAsync),
            OperationId = "InputProducts_Delete",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InputProduct.InUse", "errorCode")
                ]
            }
        },
    };
}
