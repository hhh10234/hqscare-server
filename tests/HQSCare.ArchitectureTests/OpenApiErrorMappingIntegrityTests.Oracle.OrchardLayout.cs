using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateOrchardLayoutOracle() => new()
    {
        ["OwnedOrchards_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OwnedOrchardsController),
            ActionMethodName = nameof(OwnedOrchardsController.GetPagedAsync),
            OperationId = "OwnedOrchards_GetPaged",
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
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["MemberOrchards_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetPagedAsync),
            OperationId = "MemberOrchards_GetPaged",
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
                    ("MemberOrchard.Status.InvalidValue", "validationErrorItem")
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

        ["MemberOrchards_GetMemberOrchardById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetMemberOrchardByIdAsync),
            OperationId = "MemberOrchards_GetMemberOrchardById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.Id.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["MemberOrchards_RegisterMemberOrchard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.RegisterMemberOrchardAsync),
            OperationId = "MemberOrchards_RegisterMemberOrchard",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.TargetOwnerId.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.TooLong", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.InvalidUnicode", "validationErrorItem"),
                    ("MemberOrchard.Address.Required", "validationErrorItem"),
                    ("MemberOrchard.Address.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ApproximateArea.OutOfRange", "validationErrorItem"),
                    ("MemberOrchard.ContactInformation.TooLong", "validationErrorItem")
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
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("MemberOrchard.NameAlreadyExists", "errorCode"),
                    ("MemberOrchard.OwnerInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["MemberOrchards_UpdateInformation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.UpdateInformationAsync),
            OperationId = "MemberOrchards_UpdateInformation",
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
                    ("MemberOrchard.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.TooLong", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.InvalidUnicode", "validationErrorItem"),
                    ("MemberOrchard.Address.Required", "validationErrorItem"),
                    ("MemberOrchard.Address.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ApproximateArea.OutOfRange", "validationErrorItem"),
                    ("MemberOrchard.ContactInformation.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode"),
                    ("Orchard.BoundaryModificationForbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["MemberOrchards_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.UpdateStatusAsync),
            OperationId = "MemberOrchards_UpdateStatus",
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
                    ("MemberOrchard.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.IsActive.Required", "validationErrorItem"),
                    ("MemberOrchard.Reason.Required", "validationErrorItem"),
                    ("MemberOrchard.Reason.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ReasonRequired", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.AlreadyActive", "errorCode"),
                    ("MemberOrchard.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["MemberOrchards_GetAvailable"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetAvailableAsync),
            OperationId = "MemberOrchards_GetAvailable",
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
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["Orchards_GetBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetBoundaryAsync),
            OperationId = "Orchards_GetBoundary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["Orchards_ConfigureBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.ConfigureBoundaryAsync),
            OperationId = "Orchards_ConfigureBoundary",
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
                    ("MemberOrchard.Boundary.Required", "validationErrorItem"),
                    ("MemberOrchard.Boundary.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("MemberOrchard.ZonesOutsideCorrectedBoundary", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.BoundaryRequiresActiveOrchard", "errorCode"),
                    ("MemberOrchard.BoundaryOverlapsAnotherOrchard", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Orchards_GetZones"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZonesAsync),
            OperationId = "Orchards_GetZones",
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
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["Orchards_GetZoneNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZoneNameOptionsAsync),
            OperationId = "Orchards_GetZoneNameOptions",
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
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["Orchards_GetAllZones"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetAllZonesAsync),
            OperationId = "Orchards_GetAllZones",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.MapReadLimitExceeded", "errorCode")
                ]
            }
        },

        ["Orchards_GetZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZoneAsync),
            OperationId = "Orchards_GetZone",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ]
            }
        },

        ["Orchards_CreateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.CreateZoneAsync),
            OperationId = "Orchards_CreateZone",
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
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.InvalidUnicode", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.ZoneCodeAlreadyExists", "errorCode"),
                    ("Zone.ZoneCodeAllocationFailed", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Zone.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Orchards_UpdateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.UpdateZoneAsync),
            OperationId = "Orchards_UpdateZone",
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
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.InvalidUnicode", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode"),
                    ("Zone.DoesNotContainAllPlantingRows", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Zone.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Orchards_DeleteZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.DeleteZoneAsync),
            OperationId = "Orchards_DeleteZone",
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
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.CannotDeleteWithRows", "errorCode"),
                    ("Zone.CannotDeleteWithHistory", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },

        ["Orchards_GetSpatialSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetSpatialSummaryAsync),
            OperationId = "Orchards_GetSpatialSummary",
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
                    ("Common.FruitType.Unsupported", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("FruitType.NotFound", "errorCode")
                ]
            }
        },

        ["Plants_ChangeStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ChangeStatusAsync),
            OperationId = "Plants_ChangeStatus",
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
                    ("Plant.Id.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.NewStatus.Required", "validationErrorItem"),
                    ("Plant.NewStatus.InvalidValue", "validationErrorItem"),
                    ("Plant.EffectiveDate.Required", "validationErrorItem"),
                    ("Plant.Reason.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.StatusEffectiveDateInFuture", "both")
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
                    ("Plant.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Plant.CannotChangeTerminalPlant", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Plants_Replace"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ReplaceAsync),
            OperationId = "Plants_Replace",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.PlantPositionId.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.RowVersion.NotAllowed", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.PlantingDateInFuture", "both"),
                    ("Plant.StatusReasonRequired", "both"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both")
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
                    ("PlantPosition.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Plant.NoPlantToReplace", "errorCode"),
                    ("Plant.CurrentPlantChanged", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Plants_UpdateInformation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.UpdateInformationAsync),
            OperationId = "Plants_UpdateInformation",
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
                    ("Plant.Id.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.InFuture", "validationErrorItem"),
                    ("Plant.Notes.TooLong", "validationErrorItem"),
                    ("Plant.PlantingDateInFuture", "both"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both")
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
                    ("Plant.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Plant.CannotChangeTerminalPlant", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["OrchardMap_GetMap"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.GetMapAsync),
            OperationId = "OrchardMap_GetMap",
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
                    ("MemberOrchard.SelectionRequired", "errorCode"),
                    ("OrchardMap.OrchardId.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.Layers.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.OutOfRange", "validationErrorItem")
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
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },

        ["PlantingRows_GetRows"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetRowsAsync),
            OperationId = "PlantingRows_GetRows",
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
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ]
            }
        },

        ["PlantingRows_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetNameOptionsAsync),
            OperationId = "PlantingRows_GetNameOptions",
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
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("Zone.NotFound", "errorCode")]
            }
        },

        ["PlantingRows_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CreateByNameAsync),
            OperationId = "PlantingRows_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("Zone.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("PlantingRow.NameAlreadyExists", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["PlantingRows_GetRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetRowAsync),
            OperationId = "PlantingRows_GetRow",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ]
            }
        },

        ["PlantingRows_CreateRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CreateRowAsync),
            OperationId = "PlantingRows_CreateRow",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["PlantingRows_UpdateRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.UpdateRowAsync),
            OperationId = "PlantingRows_UpdateRow",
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
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.RowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [500] =
                [
                    ("PlantingRow.DistanceCalculationFailed", "errorCode")
                ]
            }
        },

        ["PlantingRows_DeleteRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.DeleteRowAsync),
            OperationId = "PlantingRows_DeleteRow",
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
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("PlantingRow.CannotDeleteWithPositions", "errorCode"),
                    ("PlantingRow.CannotDeleteWithHistory", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },

        ["PlantPositions_PreviewPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.PreviewPositionsAsync),
            OperationId = "PlantPositions_PreviewPositions",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.Mode.Invalid", "validationErrorItem"),
                    ("PlantPosition.Count.PositiveRequired", "validationErrorItem"),
                    ("PlantPosition.Count.OutOfRange", "validationErrorItem"),
                    ("PlantPosition.PositionCode.Overflow", "validationErrorItem"),
                    ("PlantPosition.Mode.AppendRequiresExistingPositions", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotRegenerateWithPlants", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("PlantPosition.RowLengthExhausted", "errorCode"),
                    ("PlantPosition.ReductionNotSupported", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["PlantPositions_ConfigurePositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.ConfigurePositionsAsync),
            OperationId = "PlantPositions_ConfigurePositions",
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
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.Mode.Invalid", "validationErrorItem"),
                    ("PlantPosition.Count.PositiveRequired", "validationErrorItem"),
                    ("PlantPosition.Count.OutOfRange", "validationErrorItem"),
                    ("PlantPosition.PositionCode.Overflow", "validationErrorItem"),
                    ("PlantPosition.LayoutSnapshotToken.Required", "validationErrorItem"),
                    ("PlantPosition.LayoutSnapshotToken.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.Mode.AppendRequiresExistingPositions", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode"),
                    ("PlantPosition.AppendRequiresExistingPositions", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotRegenerateWithPlants", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("PlantPosition.LayoutStale", "errorCode"),
                    ("PlantPosition.RowLengthExhausted", "errorCode"),
                    ("PlantPosition.ReductionNotSupported", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["PlantPositions_CorrectPositionCoordinates"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.CorrectPositionCoordinatesAsync),
            OperationId = "PlantPositions_CorrectPositionCoordinates",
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
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.PositionId.Required", "validationErrorItem"),
                    ("PlantPosition.Coordinates.Required", "validationErrorItem"),
                    ("PlantPosition.Coordinates.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.Coordinates.LongitudeOutOfRange", "validationErrorItem"),
                    ("PlantPosition.Coordinates.LatitudeOutOfRange", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.ConcurrencyConflict", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["PlantPositions_GetPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.GetPositionsAsync),
            OperationId = "PlantPositions_GetPositions",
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
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode")
                ]
            }
        },

        ["Plants_RegisterPlants"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.RegisterPlantsAsync),
            OperationId = "Plants_RegisterPlants",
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
                    ("Plant.OrchardId.Required", "validationErrorItem"),
                    ("Plant.Mode.Required", "validationErrorItem"),
                    ("Plant.PositionIds.Required", "validationErrorItem"),
                    ("Plant.PositionIds.Empty", "validationErrorItem"),
                    ("Plant.PositionIds.OutOfRange", "validationErrorItem"),
                    ("Plant.PositionIds.Duplicate", "validationErrorItem"),
                    ("Plant.PositionIds.InvalidElement", "validationErrorItem"),
                    ("Plant.PositionIds.NotAllowed", "validationErrorItem"),
                    ("Plant.ZoneId.Required", "validationErrorItem"),
                    ("Plant.ZoneId.NotAllowed", "validationErrorItem"),
                    ("Plant.RowId.Required", "validationErrorItem"),
                    ("Plant.RowId.NotAllowed", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.InFuture", "validationErrorItem"),
                    ("Plant.InitialStatus.InvalidValue", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.Required", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.MismatchWithPlantingDate", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.BeforePlantingDate", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.InFuture", "validationErrorItem"),
                    ("Plant.StatusReason.Required", "validationErrorItem"),
                    ("Plant.StatusReason.NotAllowed", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.Notes.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.Required", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.Invalid", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.NotAllowed", "validationErrorItem"),
                    ("Plant.Confirmation.NotAllowedForEmptyMode", "validationErrorItem"),
                    ("Plant.BatchSizeExceeded", "errorCode"),
                    ("Plant.RowHasNoPositions", "errorCode")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("Plant.PositionRequiresReplacement", "errorCode"),
                    ("Plant.AllPositionsOccupied", "errorCode"),
                    ("Plant.OccupiedPositionsConfirmationRequired", "errorCode"),
                    ("Plant.StaleConfirmationSnapshot", "errorCode"),
                    ("Plant.ActivePlantAlreadyExistsAtPosition", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["OrchardMap_Search"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.SearchAsync),
            OperationId = "OrchardMap_Search",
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
                    ("MemberOrchard.SelectionRequired", "errorCode"),
                    ("OrchardMap.OrchardId.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.SearchTerm.Required", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("OrchardMap.LifecycleStatuses.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.ObjectTypes.InvalidValue", "validationErrorItem"),
                    ("Common.FruitType.Unsupported", "validationErrorItem")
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
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },

        ["Plants_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetByIdAsync),
            OperationId = "Plants_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.Id.Required", "validationErrorItem")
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
                    ("Plant.NotFound", "errorCode")
                ]
            }
        },

        ["Plants_GetPositionHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetPositionHistoryAsync),
            OperationId = "Plants_GetPositionHistory",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.PlantPositionId.Required", "validationErrorItem")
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
                    ("PlantPosition.NotFound", "errorCode")
                ]
            }
        },

        ["Orchards_GetCareSchedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetCareScheduleAsync),
            OperationId = "Orchards_GetCareSchedule",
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
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.CropSeasonId.Invalid", "validationErrorItem"),
                    ("Common.ZoneId.Invalid", "validationErrorItem"),
                    ("Common.StageId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("CareSchedule.DateRange.Invalid", "validationErrorItem"),
                    ("CareSchedule.CareType.Invalid", "validationErrorItem"),
                    ("CareSchedule.Status.Invalid", "validationErrorItem"),
                    ("CareSchedule.OperationalState.Invalid", "validationErrorItem")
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
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [503] =
                [
                    ("CareSchedule.ConsistentReadUnavailable", "errorCode")
                ]
            }
        },

        ["PlantPositions_DeletePosition"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.DeletePositionAsync),
            OperationId = "PlantPositions_DeletePosition",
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
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.PositionId.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotDeleteWithActivePlant", "errorCode"),
                    ("PlantPosition.ConcurrencyConflict", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },

        ["PlantPositions_ClearRowPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.ClearRowPositionsAsync),
            OperationId = "PlantPositions_ClearRowPositions",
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
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotClearRowWithActivePlants", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },

        ["Orchards_RelocateOrchard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.RelocateOrchardAsync),
            OperationId = "Orchards_RelocateOrchard",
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
                    ("Orchard.OrchardId.Required", "validationErrorItem"),
                    ("Orchard.TargetCenter.Required", "validationErrorItem"),
                    ("Orchard.TargetCenter.InvalidFormat", "validationErrorItem"),
                    ("Orchard.TargetCenter.LongitudeOutOfRange", "validationErrorItem"),
                    ("Orchard.TargetCenter.LatitudeOutOfRange", "validationErrorItem"),
                    ("Orchard.BoundaryRowVersion.Required", "validationErrorItem"),
                    ("Orchard.BoundaryRowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.InvalidBoundaryGeometry", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("MemberOrchard.BoundaryRequiredForRelocation", "errorCode"),
                    ("MemberOrchard.BoundaryOverlapsAnotherOrchard", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["PlantingRows_PreviewAutoGenerateLayout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.PreviewAutoGenerateLayoutAsync),
            OperationId = "PlantingRows_PreviewAutoGenerateLayout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.Required", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.Required", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.RowCount.Required", "validationErrorItem"),
                    ("PlantingRow.RowCount.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.Required", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BoundaryMarginMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.InsufficientAreaForAutoLayout", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["PlantingRows_AutoGenerateLayout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.AutoGenerateLayoutAsync),
            OperationId = "PlantingRows_AutoGenerateLayout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.Required", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.Required", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.RowCount.Required", "validationErrorItem"),
                    ("PlantingRow.RowCount.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.Required", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BoundaryMarginMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.InsufficientAreaForAutoLayout", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Orchards_CreateLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.CreateLayoutVersionAsync),
            OperationId = "Orchards_CreateLayoutVersion",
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
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.InvalidUnicode", "validationErrorItem"),
                    ("OrchardLayoutVersion.Notes.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.CropSeasonId.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OrchardLayoutVersion.MaxManualVersionsExceeded", "errorCode"),
                    ("Zone.MapReadLimitExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Orchards_GetLayoutVersions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetLayoutVersionsAsync),
            OperationId = "Orchards_GetLayoutVersions",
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
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("OrchardLayoutVersion.CropSeasonId.InvalidValue", "validationErrorItem"),
                    ("OrchardLayoutVersion.SourceType.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },

        ["Orchards_GetLayoutVersionById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetLayoutVersionByIdAsync),
            OperationId = "Orchards_GetLayoutVersionById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] = [("Zone.MapReadLimitExceeded", "errorCode")]
            }
        },

        ["Orchards_UpdateLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.UpdateLayoutVersionAsync),
            OperationId = "Orchards_UpdateLayoutVersion",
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
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.InvalidUnicode", "validationErrorItem"),
                    ("OrchardLayoutVersion.Notes.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Orchards_DeleteLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.DeleteLayoutVersionAsync),
            OperationId = "Orchards_DeleteLayoutVersion",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OrchardLayoutVersion.CannotDeleteSystemVersion", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },

        ["PlantingRows_CopyLayoutFromVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CopyLayoutFromVersionAsync),
            OperationId = "PlantingRows_CopyLayoutFromVersion",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.SourceZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.SourceZoneNotFoundInVersion", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("Zone.VersionLayoutIncompatibleWithCurrentPolygon", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
    };
}
